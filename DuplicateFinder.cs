using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Collections.Generic;
using System.Security.Cryptography;

namespace Nabiz
{
    internal sealed class CopyGroup
    {
        public readonly List<RecycleCandidate> Copies = new List<RecycleCandidate>();
        public RecycleCandidate Keep;
        public long Extra { get { return Copies.Count < 2 ? 0 : Copies[0].Size * (Copies.Count - 1); } }

        // Hold the chosen original open without write/delete sharing through the Shell operation.
        public FileStream VerifyPair(RecycleCandidate other, CancellationToken token)
        {
            if (Keep == null || other == Keep || !Copies.Contains(Keep) || !Copies.Contains(other)) return null;
            var original = Keep.OpenVerified();
            try
            {
                using (var copy = other.OpenVerified())
                {
                    if (DuplicateFinder.Equal(original, copy, token)) return original;
                }
            }
            catch { original.Dispose(); throw; }
            original.Dispose();
            return null;
        }
    }

    internal sealed class DuplicateFinder
    {
        public readonly List<CopyGroup> Groups = new List<CopyGroup>();
        public int Examined, Skipped;
        public bool Limited;
        private const int Block = 131072;

        private static string Digest(RecycleCandidate file, byte[] buffer, CancellationToken token)
        {
            using (var input = file.OpenVerified())
            using (var sha = SHA256.Create())
            {
                int count;
                while ((count = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    token.ThrowIfCancellationRequested();
                    sha.TransformBlock(buffer, 0, count, null, 0);
                }
                sha.TransformFinalBlock(buffer, 0, 0);
                return Convert.ToBase64String(sha.Hash);
            }
        }

        public static bool Equal(Stream first, Stream other, CancellationToken token)
        {
            if (first.Length != other.Length) return false;
            var a = new byte[Block];
            var b = new byte[Block];
            int count;
            while ((count = first.Read(a, 0, a.Length)) > 0)
            {
                token.ThrowIfCancellationRequested();
                int pos = 0;
                while (pos < count)
                {
                    int read = other.Read(b, pos, count - pos);
                    if (read == 0) return false;
                    pos += read;
                }
                for (int i = 0; i < count; i++) if (a[i] != b[i]) return false;
            }
            return other.ReadByte() == -1;
        }

        public static DuplicateFinder Find(string directory, long minimum, ProtectedFolders rules,
            CancellationToken token, Action<int,int> progress)
        {
            var index = SpaceIndex.Read(directory, token, null, 250000, rules);
            var result = new DuplicateFinder { Limited = index.Limited, Skipped = index.Skipped };
            var sizes = index.Root.Files().Where(f => f.Bytes > 0 && f.Bytes >= minimum)
                .GroupBy(f => f.Bytes).Where(g => g.Count() > 1).OrderByDescending(g => g.Key).ToList();
            var buffer = new byte[Block];
            int total = sizes.Sum(g => g.Count());
            int processed = 0;
            var timer = System.Diagnostics.Stopwatch.StartNew();
            foreach (var size in sizes)
            {
                var byDigest = new Dictionary<string,CopyGroup>();
                foreach (var file in size)
                {
                    token.ThrowIfCancellationRequested();
                    processed++;
                    if (progress != null && (timer.ElapsedMilliseconds >= 200 || processed == 1))
                    {
                        progress(processed, total);
                        timer.Restart();
                    }
                    try
                    {
                        var candidate = RecycleCandidate.From(file, rules);
                        if (candidate == null) { result.Skipped++; continue; }
                        string digest = Digest(candidate, buffer, token);
                        result.Examined++;
                        CopyGroup group;
                        if (!byDigest.TryGetValue(digest, out group)) byDigest.Add(digest, group = new CopyGroup());
                        if (group.Copies.Count != 0)
                        {
                            using (var original = group.Copies[0].OpenVerified())
                            using (var copy = candidate.OpenVerified())
                            {
                                if (!Equal(original, copy, token)) { result.Skipped++; continue; }
                            }
                        }
                        group.Copies.Add(candidate);
                    }
                    catch (IOException) { result.Skipped++; }
                    catch (UnauthorizedAccessException) { result.Skipped++; }
                }
                result.Groups.AddRange(byDigest.Values.Where(g => g.Copies.Count > 1));
            }
            result.Groups.Sort((a,b) => b.Extra.CompareTo(a.Extra));
            return result;
        }
    }
}

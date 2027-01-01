using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Nabiz
{
    [DataContract]
    internal class ReleaseAsset
    {
        [DataMember(Name="name")] public string Name { get; set; }
        [DataMember(Name="browser_download_url")] public string Url { get; set; }
        [DataMember(Name="size")] public long Size { get; set; }
        [DataMember(Name="digest")] public string Digest { get; set; }
    }

    [DataContract]
    internal class ReleaseInfo
    {
        [DataMember(Name="tag_name",IsRequired=true)] public string Tag { get; set; }
        [DataMember(Name="draft",IsRequired=true)] public bool Draft { get; set; }
        [DataMember(Name="prerelease",IsRequired=true)] public bool Preview { get; set; }
        [DataMember(Name="assets",IsRequired=true)] public ReleaseAsset[] Assets { get; set; }
    }

    internal sealed class Updates
    {
        internal const string Home = "https://github.com/fatihcvs/Nabiz";
        internal const string Setup = "Nabiz-Setup.exe";
        internal const string Signature = "Nabiz-Setup.sig";
        private const string Endpoint = "https://api.github.com/repos/fatihcvs/Nabiz/releases/latest";
        private const int MaxPackage = 48 * 1024 * 1024;
        public static readonly Version Current = new Version(Assembly.GetExecutingAssembly().GetName().Version.ToString(3));
        public readonly string Tag;
        private readonly ReleaseAsset installer, signature;
        private Updates(string tag, ReleaseAsset exe, ReleaseAsset sig) { Tag = tag; installer = exe; signature = sig; }

        private static ReleaseAsset Require(ReleaseInfo release, string name)
        {
            var asset = release.Assets.SingleOrDefault(x => x != null && x.Name == name);
            if (asset == null || asset.Url != Home + "/releases/download/" + release.Tag + "/" + name ||
                asset.Size <= 0 || asset.Size > MaxPackage || (name == Signature && asset.Size != 384))
                throw new InvalidDataException();
            return asset;
        }

        internal static Updates Parse(byte[] json, Version installed)
        {
            ReleaseInfo release;
            using (var stream = new MemoryStream(json,false))
                release = (ReleaseInfo)new DataContractJsonSerializer(typeof(ReleaseInfo)).ReadObject(stream);
            if (release == null || release.Preview || release.Draft || release.Assets == null ||
                !Regex.IsMatch(release.Tag ?? "", @"\Av(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})\z"))
                throw new InvalidDataException();
            if (new Version(release.Tag.Substring(1)) <= installed) return null;
            var asset = Require(release, Setup);
            if (!Regex.IsMatch(asset.Digest ?? "", @"\Asha256:[a-f0-9]{64}\z")) throw new InvalidDataException();
            return new Updates(release.Tag, asset, Require(release,Signature));
        }

        internal static bool AllowedRedirect(Uri location)
        {
            return location != null && location.IsAbsoluteUri && location.Scheme == "https" &&
                location.IsDefaultPort && location.UserInfo.Length == 0 &&
                (location.Host == "release-assets.githubusercontent.com" || location.Host == "objects.githubusercontent.com");
        }

        private static byte[] Read(string url, int limit, bool asset)
        {
            var uri = new Uri(url);
            for (int i=0; i<3; i++)
            {
                var req = (HttpWebRequest)WebRequest.Create(uri);
                req.UserAgent = "Nabiz/" + Current.ToString(3);
                req.Accept = asset ? "application/octet-stream" : "application/vnd.github+json";
                req.AllowAutoRedirect = false;
                req.Timeout = req.ReadWriteTimeout = 15000;
                using (var response = (HttpWebResponse)req.GetResponse())
                {
                    int status = (int)response.StatusCode;
                    if (asset && (status == 302 || status == 307 || status == 303))
                    {
                        uri = new Uri(response.Headers["Location"], UriKind.Absolute);
                        if (!AllowedRedirect(uri)) throw new InvalidDataException();
                        continue;
                    }
                    if (status != 200 || response.ContentLength > limit) throw new InvalidDataException();
                    using (var input = response.GetResponseStream())
                    using (var buffer = new MemoryStream())
                    {
                        var chunk = new byte[65536];
                        int n;
                        while ((n = input.Read(chunk,0,chunk.Length)) > 0)
                        {
                            if (buffer.Length + n > limit) throw new InvalidDataException();
                            buffer.Write(chunk,0,n);
                        }
                        return buffer.ToArray();
                    }
                }
            }
            throw new InvalidDataException();
        }

        public static Updates Check(Version installed)
        {
            return Parse(Read(Endpoint,1024*1024,false),installed);
        }

        internal static string PublicKey()
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("ReleaseKey.xml"))
            using (var reader = new StreamReader(s, Encoding.UTF8)) return reader.ReadToEnd().Trim();
        }

        internal bool Verify(byte[] data, byte[] proof, string key)
        {
            if (data.LongLength != installer.Size || proof.LongLength != signature.Size) return false;
            string digest;
            using (var hash = SHA256.Create()) digest = BitConverter.ToString(hash.ComputeHash(data)).Replace("-","").ToLowerInvariant();
            if ("sha256:" + digest != installer.Digest) return false;
            byte[] message = Encoding.UTF8.GetBytes("Nabiz\n" + Tag + "\n" + digest);
            using (var rsa = new RSACryptoServiceProvider(new CspParameters(24) { Flags = CspProviderFlags.CreateEphemeralKey }))
            {
                rsa.FromXmlString(key);
                return rsa.VerifyData(message, CryptoConfig.MapNameToOID("SHA256"), proof);
            }
        }

        public byte[] Download()
        {
            byte[] sig = Read(signature.Url,(int)signature.Size,true);
            byte[] bytes = Read(installer.Url,(int)installer.Size,true);
            if (!Verify(bytes,sig,PublicKey())) throw new InvalidDataException();
            return bytes;
        }

        // Only entered after the user accepts, verified bytes are held in memory,
        // the app closes normally and its single-instance mutex is released.
        public static Process Launch(byte[] verified)
        {
            string dir = Path.Combine(Preferences.DirectoryName,"Updates",Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir,Setup);
            using (var output = new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                output.Write(verified,0,verified.Length);
            using (var check = new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
            using (var sha = SHA256.Create())
            {
                if (check.Length != verified.Length || !sha.ComputeHash(check).SequenceEqual(sha.ComputeHash(verified)))
                    throw new InvalidDataException();
                string lang = new[] { "english", "turkish", "german", "spanish", "french" }[L.Index];
                return Process.Start(new ProcessStartInfo(path, "/SILENT /NORESTART /NABIZUPDATE=1 /LANG=" + lang) { WorkingDirectory=dir, UseShellExecute=false });
            }
        }
    }
}

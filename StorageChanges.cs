using System;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Collections.Generic;
using System.Text;
using System.Threading;

namespace Nabiz
{
    [DataContract]
    internal class FolderBasis
    {
        [DataMember] public string Root;
        [DataMember] public long Stamp;
        [DataMember] public int Skipped;
        [DataMember] public Dictionary<string,long> Sizes = new Dictionary<string,long>(StringComparer.Ordinal);
        public long Total { get { return Sizes.Values.Sum(); } }
        public string Date {get {return new DateTime(Stamp,DateTimeKind.Utc).ToLocalTime().ToString("g",L.Culture);}}
        public static FolderBasis Take(SpaceNode node, DateTime measured, int skipped)
        {
            var basis=new FolderBasis {Root=node.FullPath.TrimEnd('\\'),Stamp=measured.Ticks,Skipped=skipped};
            basis.Sizes[""]=0;
            foreach(var entry in node.Children)
            {
                if(entry.Folder) basis.Sizes.Add(entry.Name,entry.Bytes);
                else basis.Sizes[""]+=entry.Bytes;
                if(basis.Sizes.Count>5001) return null;
            }
            return basis;
        }
        public bool Matches(FolderBasis other)
        {
            return other!=null && string.Equals(Root,other.Root,StringComparison.OrdinalIgnoreCase);
        }
        public IEnumerable<KeyValuePair<string,long>> Changes(FolderBasis older)
        {
            if(!Matches(older)) throw new ArgumentException();
            return Sizes.Keys.Union(older.Sizes.Keys).Select(key=>{
                long a,b;
                Sizes.TryGetValue(key,out a);
                older.Sizes.TryGetValue(key,out b);
                return new KeyValuePair<string,long>(key,a-b);
            }).Where(diff=>diff.Value!=0).OrderByDescending(diff=>Math.Abs(diff.Value));
        }
        private static readonly DataContractJsonSerializer serializer=new DataContractJsonSerializer(typeof(List<FolderBasis>),
            new DataContractJsonSerializerSettings { MaxItemsInObjectGraph=200000 });
        internal static List<FolderBasis> Read()
        {
            var path=Preferences.FileName("comparisons");
            if(!File.Exists(path)) return new List<FolderBasis>();
            if(new FileInfo(path).Length>12000000) throw new InvalidDataException();
            using(var file=File.OpenRead(path))
            {
                var saved=(List<FolderBasis>)serializer.ReadObject(file);
                if(saved.Count>8 || saved.Any(x=>x.Root==null || x.Stamp<1 || x.Stamp>DateTime.MaxValue.Ticks ||
                    x.Sizes.Count>5001 || !x.Sizes.ContainsKey("") || x.Sizes.Values.Any(n=>n<0) || x.Total<0)) throw new InvalidDataException();
                return saved;
            }
        }
        public static bool Store(FolderBasis item)
        {
            try
            {
                var saved=item==null?new List<FolderBasis>():Read().Where(b=>!b.Matches(item)).Take(7).ToList();
                if(item!=null) saved.Insert(0,item);
                using(var bytes=new MemoryStream())
                {
                    serializer.WriteObject(bytes,saved);
                    return bytes.Length<=11999998 && Preferences.Save("comparisons",new[]{Encoding.UTF8.GetString(bytes.ToArray())});
                }
            }
            catch(Exception){return false;}
        }
    }

    internal sealed class FileFilter
    {
        public string Contains="";
        public int Category, Size, Age;
        public bool Installers;
        public static readonly long[] Limits={0,10L<<20,100L<<20,1L<<30};
        public static readonly int[] Days={0,30,90,365};
        public static string[] Names {get{return new[]{L.T("All types"),L.T("Video"),L.T("Images"),L.T("Audio"),L.T("Documents"),L.T("Archives"),L.T("Installers"),L.T("Other")};}}
        private static readonly string[] patterns={"",".mp4.mkv.mov.avi.wmv.webm.m4v.",".jpg.jpeg.png.gif.heic.bmp.webp.svg.tif.tiff.avif.raw.",
            ".mp3.wav.flac.ogg.m4a.aac.wma.",".pdf.doc.docx.txt.xls.xlsx.ppt.pptx.csv.rtf.md.odt.epub.",
            ".zip.rar.7z.tar.gz.bz2.iso.xz.",".msi.msix.msixbundle.appx.appxbundle.exe."};
        public static int Kind(string extension)
        {
            if(extension.Length>1 && extension.Length<=12)
                for(int i=1;i<patterns.Length;i++) if(patterns[i].Contains(extension+".")) return i;
            return 7;
        }
        public static bool SetupFile(string name)
        {
            if(name.IndexOf("unins",StringComparison.OrdinalIgnoreCase)>=0)return false;
            var ext=Path.GetExtension(name).ToLowerInvariant();
            return Kind(ext)==6 && (ext!=".exe" || name.IndexOf("setup",StringComparison.OrdinalIgnoreCase)>=0 ||
                name.IndexOf("install",StringComparison.OrdinalIgnoreCase)>=0);
        }
        public List<SpaceRow> Find(SpaceNode folder, CancellationToken token)
        {
            var rows=new List<SpaceRow>();
            var cutoff=DateTime.UtcNow.AddDays(-Days[Age]);
            foreach(var file in folder.Files())
            {
                token.ThrowIfCancellationRequested();
                if(file.Bytes<Limits[Size] || (Age!=0 && file.Modified>cutoff) ||
                    (Contains.Length>0 && file.Name.IndexOf(Contains,StringComparison.OrdinalIgnoreCase)<0) ||
                    (Category!=0 && Kind(file.Extension)!=Category) ||
                    (Installers && (!SetupFile(file.Name) || file.Modified>DateTime.UtcNow.AddDays(-30)))) continue;
                if(rows.Count==500 && rows[499].Bytes>=file.Bytes) continue;
                int lo=0,hi=rows.Count;
                while(lo<hi){int mid=(lo+hi)/2;if(rows[mid].Bytes>=file.Bytes)lo=mid+1;else hi=mid;}
                rows.Insert(lo,new SpaceRow(file));
                if(rows.Count>500)rows.RemoveAt(500);
            }
            return rows;
        }
    }
}

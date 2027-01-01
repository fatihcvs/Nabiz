using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Nabiz
{
    // Remember only an opaque identifier for the exact offer, never a device path or app name.
    internal sealed class SkippedOffers
    {
        private readonly string preference;
        private List<string> tokens;
        internal SkippedOffers(bool drivers)
        {
            preference=drivers?"skipped-drivers":"skipped-apps";
            tokens=new List<string>();
            try{
                tokens=File.ReadLines(Preferences.FileName(preference)).Take(300)
                    .Where(s=>s.Length==64 && s.All(Uri.IsHexDigit)).Distinct().ToList();
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        internal int Count{get{return tokens.Count;}}
        internal bool Contains(string key){return tokens.Contains(key);}
        internal static string Key(SoftwareOffer item)
        {
            using(var sha=SHA256.Create()){
                byte[] value=Encoding.UTF8.GetBytes(item.Id.ToUpperInvariant()+"\n"+item.Available);
                return BitConverter.ToString(sha.ComputeHash(value)).Replace("-","");
            }
        }
        internal bool Set(string key,bool hidden)
        {
            var next=tokens.Where(s=>s!=key).ToList();
            if(hidden)next.Insert(0,key);
            return Save(next.Take(300).ToArray());
        }
        internal bool Clear(){return Save(new string[0]);}
        private bool Save(string[] next)
        {
            if(!Preferences.Save(preference,next))return false;
            tokens=next.ToList();return true;
        }
    }
}

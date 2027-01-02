using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Text.RegularExpressions;

namespace Nabiz
{
    internal sealed class DriverMatch
    {
        internal string Instance,Name,Group;
        internal string[] Ids;
        internal static List<DriverMatch> Inventory()
        {
            var items=new List<DriverMatch>();
            using(var reader=new ManagementObjectSearcher(@"root\cimv2",
                "SELECT Name,DeviceID,HardwareID,CompatibleID,PNPClass FROM Win32_PnPEntity WHERE Present=True"))
            using(var records=reader.Get())
            foreach(ManagementBaseObject e in records)
            using(e){
                var ids=((string[])e["HardwareID"]??new string[0]).Concat((string[])e["CompatibleID"]??new string[0]).ToArray();
                items.Add(new DriverMatch{Instance=Convert.ToString(e["DeviceID"]),Name=Convert.ToString(e["Name"]),
                    Group=Convert.ToString(e["PNPClass"]),Ids=ids});
            }
            return items;
        }

        internal static DriverRow Unique(string hardware,IEnumerable<DriverMatch> devices,Func<string,DriverRow,bool> read)
        {
            if(string.IsNullOrWhiteSpace(hardware))return null;
            var hits=devices.Where(x=>x.Ids.Contains(hardware,StringComparer.OrdinalIgnoreCase)).Take(2).ToArray();
            if(hits.Length!=1 || string.IsNullOrWhiteSpace(hits[0].Instance))return null;
            var device=hits[0];
            var row=new DriverRow{Name=device.Name,Group=device.Group};
            return read(device.Instance,row) && row.Instance==device.Instance?row:null;
        }

        internal static DriverRow Active(string instance)
        {
            var row=new DriverRow();
            return DeviceProperties.Refresh(instance,row)?row:null;
        }
        internal static string Target(string title)
        {
            var version=Regex.Match(title??"", @"(?:^|[\s·-])(\d+(?:\.\d+){1,3})\s*$");
            return version.Success?version.Groups[1].Value:"";
        }
        internal static bool Newer(DriverRow device,string target,DateTime date)
        {
            Version old,next;
            if(device==null || !Version.TryParse(device.Version,out old) || !Version.TryParse(target,out next) ||
               (date.Year>1900 && device.Date.Year>1900 && date.Date<device.Date.Date))return false;
            return Normalize(next)>Normalize(old);
        }
        internal static bool Same(string a,string b)
        {
            Version x,y;
            return Version.TryParse(a,out x) && Version.TryParse(b,out y) && Normalize(x)==Normalize(y);
        }
        private static Version Normalize(Version v){return new Version(v.Major,v.Minor,Math.Max(0,v.Build),Math.Max(0,v.Revision));}
        internal static bool Exportable(DriverRow device)
        {
            return device!=null && device.Problem==0 && !string.IsNullOrWhiteSpace(device.Instance) &&
                Regex.IsMatch(device.Inf??"",@"\Aoem[0-9]+\.inf\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        }
    }
}

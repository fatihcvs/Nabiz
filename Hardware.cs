using System;
using System.Collections.Generic;
using System.Management;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Nabiz
{
    internal sealed class HardwareReport
    {
        public sealed class Drive
        {
            public string Name, Id;
            public long Size;
            public int Health, Temperature=-1;
            public string Status { get { return L.T(Health==0?"Healthy":Health==1?"Warning":Health==2?"Unhealthy":"Unknown"); } }
        }
        public int CpuTemperature=-1;
        public List<Drive> Drives = new List<Drive>();
        public DateTime Time;
        public static int Reading(object value)
        {
            double temp;
            return double.TryParse(Convert.ToString(value,CultureInfo.InvariantCulture),NumberStyles.Float,CultureInfo.InvariantCulture,out temp)
                && temp>=1 && temp<=150 ? (int)Math.Round(temp) : -1;
        }

        private static void Query(string space,string query,Action<ManagementBaseObject> accept)
        {
            var settings=new EnumerationOptions { Timeout=TimeSpan.FromSeconds(4), ReturnImmediately=true, Rewindable=false };
            try
            {
                using(var reader=new ManagementObjectSearcher(new ManagementScope(space),new ObjectQuery(query),settings))
                using(var objects=reader.Get())
                {
                    foreach(ManagementBaseObject row in objects)
                    using(row) { accept(row); }
                }
            }
            catch(ManagementException) { }
            catch(UnauthorizedAccessException) { }
            catch(System.Runtime.InteropServices.COMException) { }
            catch(System.Security.SecurityException) { }
        }

        public static HardwareReport Read()
        {
            var result=new HardwareReport();
            const string storage=@"root\Microsoft\Windows\Storage";
            Query(storage,"SELECT DeviceId,FriendlyName,HealthStatus,Size FROM MSFT_PhysicalDisk",d=>{
                long size;
                int status;
                result.Drives.Add(new Drive { Name=Convert.ToString(d["FriendlyName"]), Id=Convert.ToString(d["DeviceId"]),
                    Size=long.TryParse(Convert.ToString(d["Size"]),out size)?size:-1,
                    Health=int.TryParse(Convert.ToString(d["HealthStatus"]),out status)?status:-1 });
            });
            Query(storage,"SELECT DeviceId,Temperature FROM MSFT_StorageReliabilityCounter",c=>{
                string id=Convert.ToString(c["DeviceId"]);
                var matches=result.Drives.Where(d=>id.Length>0 && d.Id==id).ToArray();
                if(matches.Length==1) matches[0].Temperature=Reading(c["Temperature"]);
            });
            result.CpuTemperature=ReadCpu();
            result.Time=DateTime.Now;
            return result;
        }
        internal static int ReadCpu()
        {
            int temperature=-1;
            Query(@"root\LibreHardwareMonitor","SELECT Name,Value,Identifier FROM Sensor WHERE SensorType='Temperature'",s=>{
                string name=Convert.ToString(s["Name"]);
                if (name=="CPU Package" || name=="Core (Tctl/Tdie)" || name=="CPU (Tctl/Tdie)")
                    temperature=Math.Max(temperature,Reading(s["Value"]));
            });
            return temperature;
        }
    }

    internal partial class MainWindow
    {
        private HardwareReport hardware;
        private bool hardwareBusy;
        private async void ReadHardware()
        {
            if(hardwareBusy || closing) return;
            hardwareBusy=true;
            Render(false);
            try { hardware=await Task.Run(()=>HardwareReport.Read()); }
            catch (Exception) { hardware=new HardwareReport {Time=DateTime.Now}; }
            finally { hardwareBusy=false; if(!closing && page==9 && labTab==2) Render(false); }
        }

        private static string Celsius(int value) { return value>0 && value<=150 ? value+" °C" : "—"; }
        private void HardwarePage()
        {
            var button=Ui.Button(hardwareBusy?L.T("Scanning…"):L.T("Refresh"),ReadHardware,"\uE72C",true);
            button.IsEnabled=!hardwareBusy;
            actions.Children.Add(Ui.Space(Ui.Button(L.T("Drivers"),ShowDrivers,"\uE950"),0,0,9));
            actions.Children.Add(button);
            var last=history.Latest;
            var gpu=Ui.Text("",20,Ui.Colors[2],true);
            var cpu=Ui.Text(Celsius(hardware==null?-1:hardware.CpuTemperature),20,Ui.Mint,true);
            var body=Ui.Stack(Ui.Pair(Ui.Text(L.T("Temperatures"),18,Ui.White,true),
                Ui.Text(hardware==null?"":hardware.Time.ToString("HH:mm:ss"),13,Ui.Muted)),Ui.Rule(),
                Ui.Pair(Ui.Stack(Ui.Text(History.Names[0],14,Ui.Mint,true),
                    Ui.Space(Ui.Paragraph(last==null?"":last.CpuName,13),0,4)),cpu),
                Ui.Rule(), Ui.Pair(Ui.Stack(Ui.Text(History.Names[2],14,Ui.Colors[2],true),
                    Ui.Space(Ui.Paragraph(last==null?"":last.GpuName,13),0,4)),gpu));
            content.Children.Add(Ui.Box(body));
            refresh+=delegate
            {
                var point=history.Latest;
                gpu.Text=Celsius(point==null || DateTime.UtcNow-point.Time>TimeSpan.FromSeconds(8)?-1:point.Temperature);
            };
            var list=Ui.Stack(Ui.Text(L.T("Physical drives"),18,Ui.White,true));
            if(hardware!=null)
                foreach(var d in hardware.Drives)
                {
                    list.Children.Add(Ui.Rule());
                    var title=Ui.Stack(Ui.Text(d.Name,15,Ui.White,true),Ui.Space(Ui.Text(Format.Size(d.Size),13,Ui.Muted),0,3));
                    var state=Ui.Badge(d.Status,d.Health==0?Ui.Mint:d.Health==1 || d.Health==2?Ui.Amber:Ui.Muted);
                    list.Children.Add(Ui.Pair(title,Ui.Inline(Ui.Space(Ui.Text(Celsius(d.Temperature),15,Ui.Muted),0,0,20),state)));
                }
            if(hardware==null || hardware.Drives.Count==0) list.Children.Add(Ui.Space(Ui.Paragraph(hardwareBusy?L.T("Scanning…"):L.T("Drive information unavailable.")),0,10));
            content.Children.Add(Ui.Space(Ui.Box(list),0,14));
            content.Children.Add(Ui.Space(Ui.Paragraph(L.T("Windows reports drive health. A dash means no sensor data. CPU temperature requires a running LibreHardwareMonitor provider. Refresh for CPU and disk readings."),13),0,14));
        }
    }
}

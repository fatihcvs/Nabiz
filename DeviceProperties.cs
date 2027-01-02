using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Nabiz
{
    // The WMI inventory can still contain the previous driver immediately after installation.
    // Read the active device node by instance ID, never by a possibly shared display name.
    internal static class DeviceProperties
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct PropertyKey {public Guid Set;public uint Id;}
        private static readonly Guid DriverSet=new Guid("A8B865DD-2E3D-4094-AD97-E593A70C75D6");

        [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        private static extern uint CM_Locate_DevNodeW(out uint node,string deviceId,uint flags);
        [DllImport("cfgmgr32.dll",ExactSpelling=true)]
        private static extern uint CM_Get_DevNode_PropertyW(uint node,ref PropertyKey key,out uint type,
            [Out] byte[] data,ref uint size,uint flags);

        private static byte[] Read(uint node,uint property,uint expected)
        {
            var key=new PropertyKey{Set=DriverSet,Id=property};
            var data=new byte[1024];
            uint size=(uint)data.Length,type;
            if(CM_Get_DevNode_PropertyW(node,ref key,out type,data,ref size,0)!=0 || type!=expected ||
               size==0 || size>data.Length || size%2!=0)return null;
            Array.Resize(ref data,(int)size);
            return data;
        }
        private static string Text(uint node,uint property)
        {
            var bytes=Read(node,property,0x12);
            return bytes==null?"":Encoding.Unicode.GetString(bytes).TrimEnd('\0').Trim();
        }
        [DllImport("cfgmgr32.dll",ExactSpelling=true)]
        private static extern uint CM_Get_DevNode_Status(out uint status,out uint problem,uint node,uint flags);
        internal static bool Refresh(string instance,DriverRow row)
        {
            uint node;
            if(string.IsNullOrWhiteSpace(instance) || CM_Locate_DevNodeW(out node,instance,0)!=0)return false;
            string version=Text(node,3);
            if(version.Length==0)return false;
            uint flags,problem;
            row.Problem=CM_Get_DevNode_Status(out flags,out problem,node,0)==0?(int)problem:-1;
            row.Instance=instance;
            row.Inf=Text(node,5);
            string provider=Text(node,9);
            byte[] date=Read(node,2,0x10);
            if(row.Version!=version)row.Date=DateTime.MinValue;
            row.Version=version;
            if(provider.Length>0)row.Provider=provider;
            if(date!=null && date.Length==8){
                long fileTime=BitConverter.ToInt64(date,0);
                if(fileTime>0 && fileTime<=DateTime.MaxValue.ToFileTimeUtc())row.Date=DateTime.FromFileTimeUtc(fileTime);
            }
            return true;
        }
    }
}

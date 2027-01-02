using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;

namespace Nabiz
{
    // A folder is one Shell operation. Never delete individual children as a fallback.
    internal sealed partial class RecycleCandidate
    {
        private SpaceNode directory;
        private List<RecycleCandidate> descendants;
        private static bool FolderAllowed(string path,ProtectedFolders rules)
        {
            if(rules==null || rules.Covers(path) || !Allowed(path,false))return false;
            string root=path.TrimEnd('\\');
            if(IsInside(DriverVault.Root,root))return false;
            if(root.Length<4 || Path.GetFileName(root).Equals("Downloads",StringComparison.OrdinalIgnoreCase))return false;
            foreach(Environment.SpecialFolder id in new[]{Environment.SpecialFolder.DesktopDirectory,Environment.SpecialFolder.MyDocuments,
                Environment.SpecialFolder.MyPictures,Environment.SpecialFolder.MyMusic,Environment.SpecialFolder.MyVideos,
                Environment.SpecialFolder.UserProfile,Environment.SpecialFolder.Favorites,Environment.SpecialFolder.LocalApplicationData})
            {
                string special=Environment.GetFolderPath(id);
                if(special.Length>0 && (string.Equals(special,root,StringComparison.OrdinalIgnoreCase)||IsInside(special,root)))return false;
            }
            return !rules.Paths.Any(p=>IsInside(p,root)) && !IsInside(AppDomain.CurrentDomain.BaseDirectory,root);
        }
        private static RecycleCandidate FolderIdentity(SpaceNode node,ProtectedFolders rules)
        {
            string path=node.FullPath;
            if(!FolderAllowed(path,rules))return null;
            const FileAttributes reject=FileAttributes.ReadOnly|FileAttributes.Hidden|FileAttributes.System|
                FileAttributes.ReparsePoint|FileAttributes.Offline|FileAttributes.Encrypted;
            using(var handle=CreateFile(path,0x80,7,IntPtr.Zero,3,0x02200000,IntPtr.Zero))
            {
                Info data;
                if(handle.IsInvalid || !GetFileInformationByHandle(handle,out data) ||
                    ((FileAttributes)data.Attributes & (reject|FileAttributes.Directory))!=FileAttributes.Directory)return null;
                var final=new System.Text.StringBuilder(512);
                uint length=GetFinalPathNameByHandle(handle,final,512,0);
                if(length==0||length>=512||!string.Equals(final.ToString(),@"\\?\"+path,StringComparison.OrdinalIgnoreCase))return null;
                long time=((long)data.Modified.dwHighDateTime<<32)|(uint)data.Modified.dwLowDateTime;
                var stamp=DateTime.FromFileTimeUtc(time);
                // Directory enumeration timestamps can lag the handle. Compare handle
                // timestamps between review and confirmation in SameItem instead.
                return new RecycleCandidate(path,node.Bytes,stamp,data){protection=rules,directory=node};
            }
        }
        internal static RecycleCandidate Folder(SpaceNode node,ProtectedFolders rules)
        {
            if(node==null || !node.Folder || node.Parent==null || node.Removed || node.FileCount>400)return null;
            try{
                var top=FolderIdentity(node,rules);
                if(top==null)return null;
                top.descendants=new List<RecycleCandidate>();
                var pending=new Stack<SpaceNode>();pending.Push(node);
                while(pending.Count>0)
                {
                    var here=pending.Pop();
                    if(top.descendants.Count+here.Children.Count>400)return null;
                    var names=new HashSet<string>(Directory.EnumerateFileSystemEntries(here.FullPath).Take(401),StringComparer.Ordinal);
                    if(names.Count!=here.Children.Count)return null;
                    foreach(var child in here.Children)
                    {
                        if(!names.Contains(child.FullPath))return null;
                        var file=child.Folder?FolderIdentity(child,rules):From(child,rules);
                        if(file==null)return null;
                        top.descendants.Add(file);
                        if(child.Folder)pending.Push(child);
                    }
                }
                return top;
            }catch(Exception){return null;}
        }
        private bool SameItem(RecycleCandidate next)
        {
            return next!=null&&id==next.id&&volume==next.volume&&modified==next.modified&&Size==next.Size&&PathName==next.PathName;
        }
        private bool TreeUnchanged()
        {
            var next=Folder(directory,protection);
            return SameItem(next) && descendants!=null && next.descendants.Count==descendants.Count &&
                descendants.Select((item,i)=>item.SameItem(next.descendants[i])).All(match=>match);
        }
        internal static string BlockReason(SpaceNode node,ProtectedFolders rules)
        {
            try
            {
                if(!rules.Available)return L.T("Protection settings could not be read. File operations are disabled.");
                if(rules.Covers(node.FullPath))return L.T("This folder is protected.");
                if(node.Folder && node.FileCount>400)return L.T("Over 400 items. Open the folder and select individual files.");
                if(!Allowed(node.FullPath,false))return L.T("Protected location, file type or unsupported drive. Choose personal files on a fixed NTFS drive.");
                if(node.Folder)return L.T("Folder changed or contains unsupported items. Open it and select individual files.");
            }catch(Exception){}
            return L.T("View only. This file may be protected, changed, linked or in use.");
        }
    }
}

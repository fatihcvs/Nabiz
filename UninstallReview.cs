using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;

namespace Nabiz
{
    internal static class AppRemoval
    {
        [DllImport("msi.dll",CharSet=CharSet.Unicode)]
        private static extern uint MsiGetProductInfo(string code,string prop,StringBuilder data,ref uint size);

        public static string Package(InstalledApp app)
        {
            Guid id;
            if(!Guid.TryParseExact(app.Msi,"B",out id))return null;
            var code=id.ToString("B").ToUpperInvariant();
            var name=new StringBuilder(512);
            uint n=(uint)name.Capacity;
            try{
                return MsiGetProductInfo(code,"ProductName",name,ref n)==0 && name.ToString()==app.Name ? code : null;
            }catch(Exception){return null;}
        }

        internal static bool Valid(string label)
        {
            return !string.IsNullOrWhiteSpace(label) && label.Length>=2 && label.Length<=140 && label.Trim()==label &&
                !label.StartsWith(".") && !label.EndsWith(".") && label.IndexOfAny(Path.GetInvalidFileNameChars())<0 &&
                !new[]{"Windows","Microsoft","Packages","Programs","Temp","Common Files","Application Data","Local","Roaming","Nabiz","Nabız"}.Contains(label,StringComparer.OrdinalIgnoreCase);
        }
        internal static bool Absent(string label,IEnumerable<InstalledApp> installed)
        {
            return Valid(label) && !installed.Any(x=>x.Name.Equals(label,StringComparison.OrdinalIgnoreCase) ||
                x.Name.StartsWith(label+" ",StringComparison.OrdinalIgnoreCase));
        }
        internal static List<SpaceIndex> Inspect(string label,IEnumerable<string> roots,ProtectedFolders rules,CancellationToken token)
        {
            var results=new List<SpaceIndex>();
            if(!Valid(label))return results;
            foreach(var root in roots.Where(s=>!string.IsNullOrEmpty(s)).Distinct(StringComparer.OrdinalIgnoreCase)){
                token.ThrowIfCancellationRequested();
                string path=Path.Combine(root,label);
                if(!Directory.Exists(path)||rules.Covers(path))continue;
                try{results.Add(SpaceIndex.Read(path,token,null,30000,rules));}
                catch(IOException){}catch(UnauthorizedAccessException){}
            }
            return results;
        }
    }
    internal partial class MainWindow
    {
        private bool remnants, inspecting;
        private string removedName="";
        private string inspectNote;
        private List<SpaceIndex> leftovers=new List<SpaceIndex>();

        private void Uninstall(InstalledApp item)
        {
            if(working || inspecting || !InstalledApp.List().Any(a=>a.Key==item.Key && a.Msi==item.Msi))return;
            string code=AppRemoval.Package(item);
            string note=code==null ? L.T("Select this app in Windows Settings and confirm there. Return here to review folders.") :
                L.T("Open the Windows Installer removal dialog? Return here to review folders.");
            if(!Confirm(L.T("Uninstall"),item.Name+"   "+item.Version+"\n"+item.Publisher+"\n\n"+note))return;
            removedName=item.Name;remnants=true;leftovers.Clear();inspectNote=null;
            Render(true);
            try{
                if(code!=null){
                    if(AppRemoval.Package(item)!=code)throw new IOException();
                    var exe=Path.Combine(Environment.SystemDirectory,"msiexec.exe");
                    using(var proc=Process.Start(new ProcessStartInfo(exe,"/x "+code){UseShellExecute=false})){}
                }
                else using(var proc=Process.Start(new ProcessStartInfo("ms-settings:appsfeatures"){UseShellExecute=true})){}
                Journal.Add(5,1);InvalidateCare();
            }catch(Exception){Tell(L.T("Open this page from Windows Settings."));}
        }

        private async void ReviewLeftovers()
        {
            if(inspecting||working||closing)return;
            var name=removedName.Trim();
            if(!AppRemoval.Valid(name)){Tell(L.T("Enter an exact app folder name."));return;}
            inspecting=true;leftovers.Clear();inspectNote=null;Render(false);
            try{
                var token=stopped.Token;
                var roots=new[]{Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)};
                var result=await Task.Run(()=>!AppRemoval.Absent(name,InstalledApp.List()) ? null : AppRemoval.Inspect(name,roots,protection,token),token);
                if(result==null)inspectNote=L.T("Still listed in Windows. Finish uninstalling first.");
                else{leftovers=result;if(result.Count==0)inspectNote=L.T("No matching files");}
            }
            catch(Exception){inspectNote=L.T("Scan failed. Check access and try again.");}
            finally{inspecting=false;if(!closing&&page==3&&remnants)Render(false);}
        }
        private void RemnantPanel()
        {
            var input=new TextBox{Text=removedName,IsEnabled=!inspecting,FontSize=14,MinWidth=200,MaxLength=140,Padding=new Thickness(10,7,10,7),
                Background=Ui.Brush("#10151D"),BorderBrush=Ui.Brush(Ui.Line),Foreground=Ui.Brush(Ui.White),CaretBrush=Ui.Brush(Ui.Mint)};
            var check=Ui.Button(inspecting?L.T("Scanning…"):L.T("Review"),ReviewLeftovers,"\uE721",true);
            check.IsEnabled=!inspecting;
            var resultList=Ui.Stack();
            input.TextChanged+=delegate{removedName=input.Text;leftovers.Clear();inspectNote=null;resultList.Children.Clear();};
            var card=Ui.Stack(Ui.Text(L.T("Enter an exact app folder name."),17,Ui.White,true),Ui.Space(Ui.Pair(Ui.Space(input,0,0,10),check),0,14),
                Ui.Space(Ui.Paragraph(L.T("Checks common application folders for exact names. Matches may include personal data or shared files. Review only."),13),0,11));
            content.Children.Add(Ui.Space(Ui.Box(card,"#153139",18,15,"#2E4857"),0,0,0,14));
            if(inspectNote!=null)resultList.Children.Add(Ui.Paragraph(inspectNote));
            foreach(var index in leftovers)
            {
                var node=index.Root;
                var title=Ui.Paragraph(node.FullPath,14,Ui.White);
                var reveal=Ui.Button(L.T("Show in folder"),delegate{
                    if(!protection.Covers(node.FullPath)&&Directory.Exists(node.FullPath))
                        Launch(node.FullPath);
                });
                var info=Ui.Text(Format.Size(node.Bytes)+"    ·    "+node.FileCount+" "+L.T("files"),14,Ui.Mint,true);
                var summary=Ui.Stack(Ui.Pair(Ui.Stack(title,Ui.Space(info,0,6)),reveal));
                if(index.Limited||index.Skipped>0)summary.Children.Add(Ui.Paragraph(L.T("Partial results. Some items could not be checked."),13,Ui.Amber));
                foreach(var folder in node.Children.Take(8)){
                    summary.Children.Add(Ui.Rule());
                    summary.Children.Add(Ui.Pair(Ui.Text(folder.Name,13,Ui.Muted),Ui.Text(Format.Size(folder.Bytes),13,Ui.White)));
                }
                resultList.Children.Add(Ui.Space(Ui.Box(summary),0,0,0,12));
            }
            content.Children.Add(resultList);
        }
    }
}

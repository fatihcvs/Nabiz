using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

namespace Nabiz
{
    internal partial class MainWindow
    {
        private DateTime mapStamp;
        private FolderBasis lastMap;
        private FileFilter filters=new FileFilter();
        private readonly Dictionary<SpaceNode,RecycleCandidate> basket=new Dictionary<SpaceNode,RecycleCandidate>();
        private bool reviewing;

        private static ComboBox Choice(string[] items,int index,string title)
        {
            var box=new ComboBox {ItemsSource=items,SelectedIndex=index,FontSize=13,Padding=new Thickness(6,5,6,5),ToolTip=title,
                Foreground=Ui.Brush(Ui.White),Background=Ui.Brush("#10151D"),BorderBrush=Ui.Brush(Ui.Line)};
            System.Windows.Automation.AutomationProperties.SetName(box,title);
            return box;
        }

        private void FilterPanel()
        {
            var type=Choice(FileFilter.Names,filters.Category,L.T("File types"));
            var size=Choice(FileFilter.Limits.Select((n,i)=>i==0?L.T("All sizes"):Format.Size(n)+" +").ToArray(),filters.Size,L.T("All sizes"));
            var age=Choice(FileFilter.Days.Select(n=>n==0?L.T("Any age"):L.F("{0}+ days",n)).ToArray(),filters.Age,L.T("Any age"));
            var name=new TextBox {Text=filters.Contains,FontSize=14,Padding=new Thickness(7,5,7,5),MaxLength=180,ToolTip=L.T("File name"),
                Background=Ui.Brush("#10151D"),Foreground=Ui.Brush(Ui.White),CaretBrush=Ui.Brush(Ui.Mint),BorderBrush=Ui.Brush(Ui.Line)};
            System.Windows.Automation.AutomationProperties.SetName(name,L.T("File name"));
            Action apply=delegate {
                filters=new FileFilter{Contains=name.Text.Trim(),Category=type.SelectedIndex,Size=size.SelectedIndex,Age=age.SelectedIndex};
                Browse(currentFolder,3,null);
            };
            name.KeyDown+=delegate(object sender,System.Windows.Input.KeyEventArgs e){if(e.Key==System.Windows.Input.Key.Enter)apply();};
            var grid=Ui.Columns(-1.2,9,-1,9,-1,9,-1,9,0);
            Ui.Place(grid,name,0);Ui.Place(grid,type,2);Ui.Place(grid,size,4);Ui.Place(grid,age,6);
            Ui.Place(grid,Ui.Button(L.T("Search"),apply,"\uE721",true),8);
            var info=Ui.Pair(Ui.Text(L.T("File name"),13,Ui.Muted),Ui.Text(L.T("Largest 500 matches"),13,Ui.Muted));
            content.Children.Add(Ui.Space(Ui.Box(Ui.Stack(info,Ui.Space(grid,0,8)),Ui.CardColor,14),0,0,0,12));
            if(filters.Installers) content.Children.Add(Ui.Space(Ui.Paragraph(L.T("Installer filter active. Search resets it."),13,Ui.Amber),0,0,0,12));
        }
        private void CompareSpace()
        {
            var now=space.Limited?null:FolderBasis.Take(currentFolder,mapStamp,space.Skipped);
            FolderBasis old=null;
            try { old=FolderBasis.Read().FirstOrDefault(b=>b.Matches(now)); }
            catch(Exception) {content.Children.Add(Ui.Paragraph(L.T("Could not read saved data."),14,Ui.Amber));}
            bool pinned=old!=null;
            if(!pinned && lastMap!=null && lastMap.Matches(now)) old=lastMap;
            var save=Ui.Button(pinned?L.T("Replace baseline"):L.T("Save baseline"),delegate{
                if (now==null || (pinned && !Confirm(L.T("Replace baseline"),currentFolder.FullPath+"\n"+L.T("Continue?"))))return;
                if(!FolderBasis.Store(now)) {Tell(L.T("Could not save settings."));return;}
                Render(false);
            },"\uE74E",true);
            save.IsEnabled=now!=null;
            var clear=Ui.Button(L.T("Clear saved scans"),delegate{
                if(Confirm(L.T("Clear saved scans"),L.T("Continue?"))){
                    if(!FolderBasis.Store(null)) Tell(L.T("Could not save settings."));
                    lastMap=null;Render(false);
                }
            },"",false,true);
            var bar=Ui.Stack(Ui.Text(L.T("Folder changes"),18,Ui.White,true),
                Ui.Space(Ui.Paragraph(L.T("Rescan the same folder to compare. Save up to eight local baselines with folder names and sizes. The oldest is replaced."),13),0,6),
                Ui.Space(Ui.Inline(save,Ui.Space(clear,10)),0,14));
            content.Children.Add(Ui.Space(Ui.Box(bar,"#153139",18,15,"#2E4857"),0,0,0,12));
            if(now==null){content.Children.Add(Ui.Paragraph(L.T("Scan incomplete or over 5,000 folders. Choose a smaller folder."),14,Ui.Amber));return;}
            if(old==null || (old.Stamp==now.Stamp && old.Total==now.Total)){
                content.Children.Add(Ui.Box(Ui.Pair(Ui.Text(now.Date,15,Ui.White,true), Ui.Text(Format.Size(now.Total),18,Ui.Mint,true))));return;
            }
            var diffs=now.Changes(old).ToArray();
            var stack=Ui.Stack(Ui.Pair(Ui.Text(old.Date+"   →   "+now.Date,15,Ui.Muted),Ui.Text(SignedSize(now.Total-old.Total),21,Ui.Mint,true)),
                Ui.Space(Ui.Text(Format.Size(old.Total)+"   →   "+Format.Size(now.Total),14,Ui.White),0,3));
            if(old.Skipped>0||now.Skipped>0)stack.Children.Add(Ui.Space(Ui.Paragraph(L.T("Skipped items can affect this comparison."),13,Ui.Amber),0,7));
            if(diffs.Length==0)stack.Children.Add(Ui.Space(Ui.Text(L.T("No size changes"),14,Ui.Muted),0,14));
            else
            {
                if(diffs.Length>30)stack.Children.Add(Ui.Space(Ui.Text("30 / "+diffs.Length,13,Ui.Muted),0,8));
                foreach(var pair in diffs.Take(30))
                {
                    string key=pair.Key;
                    string color=pair.Value>0?Ui.Amber:Ui.Mint;
                    var label=Ui.Text(key==""?L.T("Files in this folder"):key,14,Ui.White,true);
                    label.ToolTip=label.Text;
                    var row=Ui.Pair(label,Ui.Text(SignedSize(pair.Value),14,color,true));
                    stack.Children.Add(Ui.Space(row,0,16));
                    stack.Children.Add(Ui.Space(Ui.Bar(100.0*Math.Abs(pair.Value)/Math.Abs(diffs[0].Value),color),0,6));
                }
            }
            content.Children.Add(Ui.Box(stack));
        }
        internal static string SignedSize(long delta){return (delta>0?"+":delta<0?"−":"")+Format.Size(Math.Abs(delta));}

        private void SelectMapFile(SpaceNode node,bool select)
        {
            if(!select) basket.Remove(node);
            else
            {
                var file=RecycleCandidate.From(node,protection,filters.Installers && spaceMode==3);
                if(file==null) {Tell(RecycleCandidate.BlockReason(node,protection));}
                else if(basket.Count>=20) Tell(L.T("Select up to 20 files."));
                else basket[node]=file;
            }
            Render(false);
        }
        private void SelectionPanel()
        {
            var title=Ui.Text(basket.Count+" "+L.T("files selected  •")+" "+Format.Size(basket.Values.Sum(f=>f.Size)),15,Ui.White,true);
            var clear=Ui.Button(L.T("Clear"),delegate{basket.Clear();reviewing=false;Render(true);},"",false,true);
            var inspect=Ui.Button(reviewing?L.T("Close"):L.T("Review"),delegate{reviewing=!reviewing;Render(true);});
            var box=Ui.Stack(Ui.Pair(title,Ui.Inline(clear,Ui.Space(inspect,6))));
            if(reviewing){
                foreach(var pair in basket.ToArray())
                {
                    var entry=pair;
                    box.Children.Add(Ui.Rule());
                    var drop=Ui.Button("×",delegate{basket.Remove(entry.Key); if(basket.Count==0)reviewing=false;Render(false);});
                    box.Children.Add(Ui.Pair(Ui.Paragraph(entry.Value.PathName,13,Ui.White),Ui.Inline(Ui.Text(Format.Size(entry.Value.Size),13,Ui.Muted),Ui.Space(drop,8))));
                }
                box.Children.Add(Ui.Rule());
                box.Children.Add(Ui.Pair(Ui.Paragraph(L.T("Space stays in use until the bin is emptied."),13,Ui.Amber),
                    Ui.Button(L.T("Move to Recycle Bin"),MoveBasket,"\uE74D")));
            }
            content.Children.Add(Ui.Space(Ui.Box(box,"#142832",16,14,"#26444B"),0,0,0,12));
        }
        private void MoveBasket()
        {
            if(working||indexing!=null||!reviewing||basket.Count==0)return;
            var items=basket.ToArray();
            string summary=items.Length+" "+L.T("files selected  •")+" "+Format.Size(items.Sum(x=>x.Value.Size));
            if(!Confirm(L.T("Move to Recycle Bin"),summary+"\n\n"+L.T("Move the reviewed files to the Recycle Bin?")))return;
            int count=RecycleReviewed(items);
            Browse(currentFolder,spaceMode,extension,L.F("Moved {0} · skipped {1}",count,items.Length-count));
        }
        private int RecycleReviewed(KeyValuePair<SpaceNode,RecycleCandidate>[] items)
        {
            long bytes=0;int count=0;
            working=true;
            try
            {
                var owner=new WindowInteropHelper(Window).Handle;
                foreach(var pair in items)
                {
                    try
                    {
                        if(!pair.Value.Recycle(owner))continue;
                        count++;bytes+=pair.Value.Size;pair.Key.RemoveFile();
                    }
                    catch(Exception){break;}
                }
            }
            finally{working=false;basket.Clear();reviewing=false;}
            if(count>0){Journal.Add(1,count,bytes);InvalidateCare();duplicateResult=null;viewedGroup=null;}
            return count;
        }
    }
}

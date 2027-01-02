using System;
using System.Linq;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Nabiz
{
    internal partial class MainWindow
    {
        private void VerifyStartupState()
        {
            // A non-startup scratch key with inert text. Never touch Windows sign-in settings.
            string key=@"Software\NabizFixture-"+Guid.NewGuid().ToString("N");
            using(var parent=Registry.CurrentUser.CreateSubKey(key))
            {
                try{
                    using(var run=parent.CreateSubKey("Examples"))
                    using(var state=parent.CreateSubKey("Flags"))
                    {
                        var enabled=new byte[12]; enabled[0]=2;
                        var app="Editor";
                        run.SetValue(app,"INERT");state.SetValue(app,enabled);
                        var toggle=StartupControl.Read(run,state,app);
                        LabCheck(toggle!=null&&!toggle.Restore&&toggle.Apply(run,state)&&((byte[])state.GetValue(app))[0]==3 &&
                            (string)run.GetValue(app)=="INERT","startup fixture disables flag without touching command");
                        var revert=StartupControl.Read(run,state,app);
                        run.SetValue(app,"DIFFERENT");
                        LabCheck(revert!=null && revert.Restore && !revert.Apply(run,state)&&StartupControl.Read(run,state,app)==null,
                            "reject startup restore for changed command");
                        run.SetValue(app,"INERT");
                        LabCheck(revert.Apply(run,state)&&((byte[])state.GetValue(app)).SequenceEqual(enabled),"startup exact restore on fixture");
                        var invalid=new byte[12]; invalid[0]=3;
                        state.SetValue(app,invalid);
                        LabCheck(!toggle.Apply(run,state)&&StartupControl.Read(run,state,app)==null,"startup external disable preserved");
                        state.SetValue(app,new byte[]{2});LabCheck(StartupControl.Read(run,state,app)==null,"unknown startup format preserved");
                        state.SetValue(app,enabled);run.SetValue(app,"Security");
                        LabCheck(StartupControl.Read(run,state,app)==null,"security app not offered a toggle");
                    }
                }finally{parent.DeleteSubKey("Examples",false);parent.DeleteSubKey("Flags",false);}
            }
            Registry.CurrentUser.DeleteSubKey(key);
        }

        private void VerifySmartFiles()
        {
            var root=Directory.CreateDirectory(Path.Combine(Environment.CurrentDirectory,"probes-"+Guid.NewGuid().ToString("N"))).FullName;
            var direct=Directory.CreateDirectory(Path.Combine(root,@"D3DSCache\abcdef0123456789")).FullName;
            var code=Directory.CreateDirectory(Path.Combine(root,@"Code\Code Cache\js")).FullName;
            var discord=Directory.CreateDirectory(Path.Combine(root,@"Discord\Code Cache\wasm")).FullName;
            Func<string,string,string> aged=(dir,name)=>{
                string path=Path.Combine(dir,name);File.WriteAllText(path,"fixture");
                File.SetCreationTimeUtc(path,DateTime.UtcNow.AddDays(-50));File.SetLastWriteTimeUtc(path,DateTime.UtcNow.AddDays(-40));return path;
            };
            var d=aged(direct,Guid.NewGuid().ToString("D")+"_VEN_0011&DEV_2233.dxcache");
            var other=aged(direct,"manual.pdf");
            var c=aged(code,"abcdef0123456789_0");
            var chat=aged(discord,"0123456789abcdef_s");
            File.WriteAllText(Path.Combine(direct,"recent.bin"),"recent");
            bool open=false;
            var rules=new ProtectedFolders();
            var profile=new BrowserCache(root,root,p=>p=="Discord" || open);
            var results=Cleanup.Find(rules,profile);
            LabCheck(results.Files.Count==2 && results.Files.All(f=>!f.Selected) && results.Files.Any(f=>f.Path==d) &&
                results.Files.Any(f=>f.Path==c)&&profile.Open[2],"smart cache allowlist age and open app");
            var editor=results.Files.Single(f=>f.Path==c);
            editor.Selected=true;open=true;
            LabCheck(!Cleanup.DeleteSelected(editor)&&File.Exists(chat)&&File.Exists(c),"reopened editor preserved");
            var cached=results.Files.Single(f=>f.Path==d);cached.Selected=true;
            LabCheck(rules.Update(direct,true)&&!Cleanup.DeleteSelected(cached)&&rules.Update(direct,false),"smart cache rechecks exclusions");
            LabCheck(Cleanup.DeleteSelected(cached)&&File.Exists(other)&&!File.Exists(d),"only selected DirectX fixture removed");
            var label="Fictional Editor";
            var location=Directory.CreateDirectory(Path.Combine(root,label)).FullName;
            aged(location,"profile.dat");
            LabCheck(!AppRemoval.Valid(@"..\Other")&&!AppRemoval.Valid("Windows")&&!AppRemoval.Valid(@"c:\test") &&
                AppRemoval.Package(new InstalledApp{Msi="/quiet other"})==null,"uninstall review rejects paths and arbitrary arguments");
            LabCheck(!AppRemoval.Absent(label,new[]{new InstalledApp{Name=label+" 4.2"}}) &&
                AppRemoval.Absent(label,new InstalledApp[0]),"listed app blocks leftover review");
            var preview=AppRemoval.Inspect(label,new[]{root},rules,CancellationToken.None);
            LabCheck(preview.Count==1 && preview[0].Root.FileCount==1 && preview[0].Root.Bytes==7 &&
                File.Exists(Path.Combine(location,"profile.dat")),"exact leftover review is read only");
            LabCheck(rules.Update(location,true)&&AppRemoval.Inspect(label,new[]{root},rules,CancellationToken.None).Count==0 &&
                rules.Update(location,false),"protected leftover ignored");
            LabCheck(!Cleanup.Find(protection,BrowserCache.Desktop()).Files.Any(f=>f.Selected),"live smart scan starts with no selections");

            var unique="NabizBatch-"+Guid.NewGuid().ToString("N");
            var first=aged(location,unique+"A.txt");
            var second=aged(location,unique+"B.txt");
            var changed=aged(location,unique+"C.txt");
            var setup=aged(location,"EditorSetup.exe");
            var exe=aged(location,"Editor.exe");
            var map=SpaceIndex.Read(location,CancellationToken.None,null);
            var installers=new FileFilter{Installers=true,Category=6,Age=1}.Find(map.Root,CancellationToken.None);
            LabCheck(installers.Count==1 && installers[0].Node.FullPath==setup && RecycleCandidate.From(installers[0].Node)==null &&
                RecycleCandidate.From(installers[0].Node,rules,true)!=null &&
                RecycleCandidate.From(map.Root.Files().Single(f=>f.FullPath==exe),rules,true)==null,"installer filter restricts executable review");
            space=map;currentFolder=map.Root;entries=SpaceRow.Query(currentFolder,0,null,CancellationToken.None);
            Navigate(6);
            var deleteButtons=Controls<Button>(content).Where(b=>System.Windows.Automation.AutomationProperties.GetName(b)==L.T("Delete")).ToArray();
            deleteButtons[entries.FindIndex(row=>row.Node.FullPath==first)].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            LabCheck(selectedFile.FullPath==first && File.Exists(first) && ActionButton(content,L.T("Move to Recycle Bin")).IsEnabled,
                "file row delete opens preview without deleting");
            selectedFile=null;Render(false);
            foreach(var item in map.Root.Files().Where(f=>f.Name.StartsWith(unique)).ToArray())SelectMapFile(item,true);
            ActionButton(content,L.T("Review")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            LabCheck(reviewing && basket.Count==3 && ActionButton(content,L.T("Move to Recycle Bin"))!=null && File.Exists(first),
                "multi-selection requires review before recycle");
            File.AppendAllText(changed,"changed");
            LabCheck(RecycleReviewed(basket.ToArray())==2 && File.Exists(changed) && !File.Exists(first) && !File.Exists(second) &&
                File.Exists(setup)&&File.Exists(exe)&&basket.Count==0,"batch skips modified file and preserves unselected files");
            DiskTests.RestoreProbe(first,unique+"A");DiskTests.RestoreProbe(second,unique+"B");
            LabCheck(File.ReadAllText(first)=="fixture"&&File.ReadAllText(second)=="fixture"&&Journal.Read().First().Bytes==14,
                "two recycled test files restored and recorded");
            // Retain the tiny remaining fixtures with this round's private evidence.
            InvalidateMap();
        }

        private void VerifySignals()
        {
            var t=DateTime.UtcNow;
            var model=new Thresholds();
            LabCheck(model.Limit.All(x=>x==0) && !model.Set(0,97) && model.Set(0,10)&&model.Set(1,90)&&model.Set(2,85)&&model.Set(3,85)
                && new Thresholds().Limit.SequenceEqual(model.Limit),"alert defaults validation and persistence");
            LabCheck(!model.Check(0,"C",3,t)&&!model.Check(0,"D",3,t.AddSeconds(2))&&!model.Check(0,"C",3,t.AddSeconds(4))&&
                model.Check(0,"C",3,t.AddSeconds(6))&&!model.Check(0,"C",3,t.AddSeconds(8)),"disk alert counts drives independently");
            LabCheck(!model.Check(1,"",90,t)&&!model.Check(1,"",90,t.AddSeconds(2))&&!model.Check(1,"",90,t.AddSeconds(30))&&
                !model.Check(1,"",93,t.AddSeconds(32))&&model.Check(1,"",90,t.AddSeconds(34)),"memory alert rejects gaps");
            model.Check(1,"",20,t.AddSeconds(36));
            for(int i=0;i<2;i++)model.Check(1,"",99,t.AddSeconds(38+2*i));
            LabCheck(!model.Check(1,"",99,t.AddSeconds(42)),"notification cooldown");
            LabCheck(!model.Check(3,"",90,t)&&model.Check(3,"",90,t.AddSeconds(30)) &&
                !model.Check(2,"",255,t)&&!model.Check(2,"",90,t.AddSeconds(2))&&!model.Check(2,"",90,t.AddSeconds(4))&&
                model.Check(2,"",90,t.AddSeconds(6)),"temperature checks reject sentinel readings");
            for(int i=0;i<4;i++)model.Set(i,0);
            alerts.Set(1,90);
            for(int j=0;j<3;j++) CheckAlerts(new Sample{Time=t.AddSeconds(j*2),Values=new double[]{20,92,30,10}});
            var host=(StackPanel)Window.FindName("AlertNotice");
            LabCheck(alertLog.Count==1 && host.Children.Count==1,"display persistent in-app notification");
            ActionButton(host,L.T("Alerts")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            LabCheck(eventTab==2 && page==4 && host.Children.Count==0,"notification opens thresholds");
            alerts.Set(1,0);alertLog.Clear();
            Journal.Add(0,2,100);
            var lines=File.ReadAllLines(Preferences.FileName("activity"));
            LabCheck(Journal.Read().Count==2 && lines.All(line=>line.Split('|').Length==5 && !line.Contains("\\")),"local maintenance history excludes paths");
            Preferences.Save("activity",Enumerable.Repeat(lines[0],100).ToArray());
            Journal.Add(3,1);
            LabCheck(Journal.Read().Count==100&& Journal.Read().First().Kind==3,"maintenance history rotates at one hundred");
            Preferences.Save("activity",new string[0]);
        }

        public void VerifyRelease15()
        {
            VerifyFolderReview();
            VerifyDriverReview();
            Navigate(0);
            ActionButton(content,L.T("Smart cleanup")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            LabCheck(page==1 && cleanTab==3 && scan==null,"home opens smart cleanup without scanning");
            Navigate(0);
            ActionButton(content,L.T("Maintenance history")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            LabCheck(page==4 && eventTab==1,"home opens local maintenance history");
            Navigate(0);
            ActionButton(content,L.T("Alerts")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            LabCheck(page==4 && eventTab==2,"home opens alert settings");
            VerifyStartupState(); VerifySmartFiles(); VerifySignals();
            var now=DateTime.UtcNow;
            var folder=new SpaceNode(null,@"D:\Studio",true,0,now);
            var files=new[]{"Launch.mp4","Preview.png","Workshop.wav","Brief.pdf","Videos.zip","Camera.mov","Notes.txt"};
            var sizes=new[]{615,98,80,74,370,179,8};
            for(int i=0;i<files.Length;i++){
                new SpaceNode(folder,files[i],false,(long)sizes[i]<<20,now.AddDays(-60));
                folder.FileCount++;folder.Bytes+=(long)sizes[i]<<20;
            }
            var f=new FileFilter{Category=1,Age=1,Size=2,Contains="cam"};
            LabCheck(f.Find(folder,CancellationToken.None).Single().Node.Name=="Camera.mov" &&
                new FileFilter{Age=3}.Find(folder,CancellationToken.None).Count==0,"combined case-insensitive age size and type filter");
            var large=new SpaceNode(null,"example",true,0,now);
            for(int i=0;i<5000;i++)new SpaceNode(large,"item"+i+".zip",false,i,now);
            var top=new FileFilter().Find(large,CancellationToken.None);
            LabCheck(top.Count==500&&top[499].Bytes==4500&&top[0].Bytes==4999,"filter returns five hundred largest matches");
            bool cancel=false;
            try{new FileFilter().Find(large,new CancellationToken(true));}catch(OperationCanceledException){cancel=true;}
            LabCheck(cancel,"filter cancellation");
            var project=new SpaceNode(null,@"D:\Projects",true,0,now);
            string[] names={"Film","Audio","Archive","Design","Exports"};
            var sizesGB=new[]{46,22,14,9,5};
            for(int i=0;i<names.Length;i++){
                new SpaceNode(project,names[i],true,(long)sizesGB[i]<<30,now);
                project.Bytes+=(long)sizesGB[i]<<30;project.FileCount+=320;
            }
            var older=FolderBasis.Take(project,now.AddDays(-7),0);
            older.Sizes["Film"]-=18L<<30;older.Sizes["Archive"]+=8L<<30;older.Sizes.Remove("Exports");older.Sizes["Backup"]=2L<<30;
            var current=FolderBasis.Take(project,now,0);
            var change=current.Changes(older).ToDictionary(x=>x.Key,x=>x.Value);
            LabCheck(current.Total-older.Total==13L<<30 && change["Film"]==18L<<30 && change["Archive"]==-(8L<<30)&&change["Exports"]==5L<<30 &&
                change["Backup"]==-(2L<<30),"folder growth shrink new and missing directories");
            LabCheck(!older.Matches(FolderBasis.Take(folder,now,0))&&FolderBasis.Take(folder,now,0).Total==folder.Bytes,
                "comparison location and loose files");
            for(int i=0;i<9;i++){var temp=FolderBasis.Take(project,now,0);temp.Root+=i;if(!FolderBasis.Store(temp)) throw new Exception("save baseline");}
            LabCheck(FolderBasis.Read().Count==8&&FolderBasis.Read()[0].Root.EndsWith("8")&&FolderBasis.Store(null)&&FolderBasis.Read().Count==0,"baseline rotation and clear");
            LabCheck(FolderBasis.Store(older)&&FolderBasis.Read().Single().Total==older.Total,"folder baseline round trip");
            Journal.Add(1,2,575L<<20);Journal.Add(0,7,216L<<20);
            foreach(int i in new[]{0,2,3,4,1}){
                ChangeLanguage(i);var lang=L.Codes[i];
                space=new SpaceIndex{Root=project};currentFolder=project;mapStamp=now;spaceMode=4;Navigate(6);
                Picture("growth-"+lang,i<2?1240:974,880);
                if(!Controls<TextBlock>(content).Any(x=>x.Text=="+18 GB"))throw new Exception("growth UI "+lang);
                space=new SpaceIndex{Root=folder};currentFolder=folder;spaceMode=3;entries=new FileFilter().Find(folder,CancellationToken.None);
                Render(true);Picture("filter-"+lang,i<2?1240:974,850);
                if(Controls<CheckBox>(content).Count()!=7||Controls<ComboBox>(content).Count()!=3)throw new Exception("filter selection");
                var formats=Controls<ComboBox>(content).First();
                formats.SelectedIndex=2;
                if(formats.Text!=L.T("Images"))throw new Exception("changed filter label");
                SetCleanTab(3);Navigate(1);Picture("smart-"+lang,974,750);
                if(ActionButton(content,L.T("Choose folder"))==null)throw new Exception("smart cleanup");
                remnants=true;Navigate(3);Picture("remnants-"+lang,974,664);
                if(ActionButton(content,L.T("Review"))==null)throw new Exception("review");
                eventTab=1;Navigate(4);Picture("journal-"+lang,974,664);
                ActionButton(content,L.T("Alerts")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Picture("thresholds-"+lang,974,765);
                if(Controls<ComboBox>(content).Count()!=4)throw new Exception("thresholds");
                var selector=Controls<ComboBox>(content).First();
                selector.SelectedIndex=1;
                if(alerts.Limit[0]!=5 || new Thresholds().Limit[0]!=5)throw new Exception("threshold choice");
                selector.SelectedIndex=0;
                Navigate(5);
                ActionButton(content,L.T("Rose")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(Palette.Accent!=2||Palette.Resolve(Ui.Mint)==Ui.Mint)throw new Exception("accent");
                SaveStyle(0,true);
                LabCheck(true,"storage cleanup history alerts and accent "+lang);
            }
            FolderBasis.Store(null);Preferences.Save("activity",new string[0]);
            new MainWindow().VerifyHub();
            new MainWindow().Verify17();
            clock.Stop();
        }

        private void VerifyFolderReview()
        {
            var root=Directory.CreateDirectory(Path.Combine(Environment.CurrentDirectory,"folders-"+Guid.NewGuid().ToString("N"))).FullName;
            var nonce="NabizFolder-"+Guid.NewGuid().ToString("N");
            var dir=Directory.CreateDirectory(Path.Combine(root,nonce)).FullName;
            var child=Directory.CreateDirectory(Path.Combine(dir,"sub")).FullName;
            var file=Path.Combine(child,"test.txt");
            File.WriteAllText(file,"Keep this sample");
            var index=SpaceIndex.Read(root,CancellationToken.None,null);
            var node=index.Root.Children.Single();
            var rules=new ProtectedFolders();
            LabCheck(RecycleCandidate.Folder(index.Root,rules)==null,"scan root never recycled");
            LabCheck(rules.Update(child,true)&&RecycleCandidate.Folder(node,rules)==null&&rules.Update(child,false),
                "protected descendant blocks folder recycle");
            var candidate=RecycleCandidate.Folder(node,rules);
            LabCheck(candidate!=null&&candidate.Current(),"ordinary folder eligible");
            using(var held=new FileStream(file,FileMode.Open,FileAccess.ReadWrite,FileShare.None))
                LabCheck(!candidate.Current(),"locked child vetoes directory recycle");
            File.AppendAllText(file,".");
            LabCheck(!candidate.Current(),"changed child vetoes directory recycle");
            var added=Path.Combine(child,"blocked.sys");
            File.WriteAllText(added,"inert");
            LabCheck(RecycleCandidate.Folder(SpaceIndex.Read(root,CancellationToken.None,null).Root.Children.Single(),rules)==null,
                "blocked child type vetoes directory recycle");
            File.Delete(added);
            var clean=SpaceIndex.Read(root,CancellationToken.None,null).Root.Children.Single();
            var pending=RecycleCandidate.Folder(clean,rules);
            File.WriteAllText(added,"inert");
            LabCheck(pending!=null&&!pending.Current(),"new file after folder review vetoes recycle");
            File.Delete(added);
            space=SpaceIndex.Read(root,CancellationToken.None,null);
            currentFolder=space.Root;entries=SpaceRow.Query(currentFolder,0,null,CancellationToken.None);
            Navigate(6);
            ActionButton(content,L.T("Delete")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            LabCheck(selectedFile==currentFolder.Children.Single()&&ActionButton(content,L.T("Move to Recycle Bin")).IsEnabled&&File.Exists(file),
                "visible folder delete opens review only");
            candidate=RecycleCandidate.Folder(selectedFile,rules);
            LabCheck(candidate.Recycle(IntPtr.Zero)&&!Directory.Exists(dir),"folder recycle disposable fixture");
            DiskTests.RestoreProbe(dir,nonce);
            LabCheck(File.ReadAllText(file)=="Keep this sample.","folder and nested file restored intact");
            InvalidateMap();
        }
        private void VerifyDriverReview()
        {
            var list=DriverRow.Inventory();
            LabCheck(list.Count>0 && list.All(r=>r.Name.Length>0 && r.Version.Length>0) && list[0].Matches(list[0].Name),
                "read-only local driver inventory and search");
            LabCheck(DriverOffers.Query=="IsInstalled=0 and IsHidden=0 and Type='Driver'" &&
                !(new DriverOffers{Code=3}).Complete,"driver search filter and incomplete status");
            localDrivers=new System.Collections.Generic.List<DriverRow>{
                new DriverRow{Name="Studio Audio",Provider="Example",Version="4.2.1",Group="MEDIA",Date=new DateTime(2026,8,10)},
                new DriverRow{Name="Studio Display",Provider="Example",Version="21.6.0",Group="DISPLAY",Date=new DateTime(2026,7,11)}
            };
            foreach(var i in new[]{0,2,3,4,1})
            {
                ChangeLanguage(i);
                remnants=false;Navigate(3);
                offers=new DriverOffers{Code=2};offers.Items.Add(new DriverPackage{Title="Example · Studio Audio · 4.2.2",Group="Sound",Id=Guid.NewGuid(),Revision=1,Bytes=712832,Action=4});
                ActionButton(content,L.T("Drivers")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Picture("drivers-"+L.Codes[i],974,734);
                if(page!=10||ActionButton(content,L.T("Optional updates"))==null ||ActionButton(actions,L.T("Check drivers"))==null ||
                   !Controls<TextBlock>(content).Any(x=>x.Text.Contains("4.2.2")) || checkingDrivers)throw new Exception("Driver UI "+i);
            }
            LabCheck(true,"drivers in five languages without automatic online search");
            offers=new DriverOffers{Code=3};Render(true);
            LabCheck(Controls<TextBlock>(content).Any(x=>x.Text==L.T("Check incomplete. Review Windows Update.")),
                "driver check failure does not claim current");
            offers=null;
        }
    }
}

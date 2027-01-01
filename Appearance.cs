using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace Nabiz
{
    internal static class Palette
    {
        public static bool Light = Load(), Motion=true;
        public static int Accent;
        internal static bool Load()
        {
            try { return File.ReadAllText(Preferences.FileName("theme")).Trim()=="light"; }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        private static readonly Dictionary<string,string> paper = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        static Palette()
        {
            try{
                var rows=File.ReadAllLines(Preferences.FileName("style"));
                int parsed;
                if(rows.Length==2 && int.TryParse(rows[0],out parsed) && parsed>=0 && parsed<=2){Accent=parsed;Motion=rows[1]=="on";}
            }catch(Exception){}
            Assign("#152F46",Ui.White);
            Assign("#455E74",Ui.Muted,"#637E95");
            Assign("#556D80",Ui.Dim,"#A7C0CE");
            Assign("#FFFFFF",Ui.CardColor,Ui.Ink,"#10151D","#112033","#101926","#202A3A","#172132","#10151E","#151D2B");
            Assign("#006C5C",Ui.Mint);
            Assign("#673FB2",Ui.Colors[1]);
            Assign("#135CA6",Ui.Colors[2],"#72A8FF","#6CC5F1");
            Assign("#975106",Ui.Amber,Ui.Colors[3]);
            Assign("#9C386C","#F1A9CA");
            Assign("#D6E2EC",Ui.Line,"#313A48","#303949","#31455A","#38485F","#283445","#456476");
            Assign("#B3DAD4","#29414A","#284B54","#2E4857","#27544D","#26464E","#26444B","#306155","#327363");
            Assign("#D1F2E9","#1A4849","#1C3737","#203C40","#213E41");
            Assign("#DCEBF7","#173040","#172742","#1A2A44");
            Assign("#E2F5F1","#153139","#162E39","#142D33","#153332","#182F30","#142832","#152630","#1A3340","#172331");
            Assign("#F5F9FD","#141B29");
            Assign("#E6EFF6","#272F3E","#161B26","#1B2433");
            Assign("#FDE1E3","#733848");
            Assign("#9B4B94DF","#D561B7FF");
            Assign("#CD128977","#ED56FBD0");
        }
        private static void Assign(string value, params string[] keys) { foreach (var key in keys) paper[key] = value; }
        internal static string Resolve(string color)
        {
            string result;
            if(Accent!=0 && color==Ui.Mint) return Accent==1?(Light?"#155DA6":"#7CC6FF"):(Light?"#9D356C":"#FF9CC7");
            if (!Light) return color;
            if (paper.TryGetValue(color,out result)) return result;
            if (color.Length == 9 && paper.TryGetValue("#"+color.Substring(3),out result)) return color.Substring(0,3)+result.Substring(1);
            return color;
        }
    }

    internal partial class MainWindow
    {
        private Forms.NotifyIcon tray;
        private System.Drawing.Icon trayIcon;
        private Forms.ContextMenuStrip trayMenu;

        private void ToggleTheme()
        {
            if (working) return;
            if (!Preferences.Save("theme",new[]{ Palette.Light ? "dark":"light" })) { Tell(L.T("Could not save settings.")); return; }
            Palette.Light = !Palette.Light;
            ApplyPalette();
            DrawUpdateNotice();
            Render(false);
        }

        private void ApplyPalette()
        {
            bool light=Palette.Light;
            var rail=(Border)Window.FindName("Rail");
            var body=(Grid)Window.FindName("Body");
            Window.Foreground=Ui.Brush(Ui.White);
            Window.Resources["ListForeground"]=Window.Foreground;
            Window.Background=((Grid)Window.FindName("Root")).Background=Ui.Brush(light ? "#F3F7FB":"#0E1118");
            rail.BorderBrush=Ui.Brush(Ui.Line);
            rail.Background=new LinearGradientBrush(Ui.Brush(light?"#F7FFFD":"#172936").Color,Ui.Brush(light?"#EFF5FB":"#101522").Color,75);
            body.Background=new LinearGradientBrush(Ui.Brush(light?"#F4F8FC":"#101927").Color,Ui.Brush(light?"#EDF3FA":"#0B101A").Color,65);
            ((TextBlock)Window.FindName("VersionText")).Foreground=Ui.Brush(Ui.Dim);
            var controls=(StackPanel)Window.FindName("Caption");
            var icons=new[]{light?"\uE708":"\uE706","\uE74B","\uE921",Window.WindowState==WindowState.Maximized?"\uE923":"\uE922","\uE8BB"};
            for(int i=0;i<icons.Length;i++) ((Button)controls.Children[i]).Content=Ui.Icon(icons[i],i<2?15:12,Ui.Muted);
            statusTime.Foreground=Ui.Brush(Ui.Dim);
            ((TextBlock)statusPanel.Children[0]).Foreground=Ui.Brush(Ui.Mint);
            UpdateStatus();
        }

        private void RestoreTray()
        {
            if(closing) return;
            Window.Show();
            if(Window.WindowState==WindowState.Minimized) Window.WindowState=WindowState.Normal;
            if(Window.ShowActivated) Window.Activate();
            if (tray != null) tray.Visible=false;
            if (refresh!=null) refresh();
        }

        private void HideToTray()
        {
            if(working || closing) return;
            try
            {
                if (tray==null)
                {
                    trayIcon=System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location);
                    if (trayIcon==null) throw new InvalidOperationException();
                    tray=new Forms.NotifyIcon { Icon=trayIcon };
                    tray.DoubleClick += delegate { RestoreTray(); };
                }
                if (trayMenu!=null) trayMenu.Dispose();
                trayMenu = new Forms.ContextMenuStrip();
                trayMenu.Items.Add(L.T("Open Nabız"),null,delegate { RestoreTray(); });
                trayMenu.Items.Add(L.T("Mark stutter"),null,delegate
                {
                    if(history.Latest == null || DateTime.UtcNow - history.Latest.Time > TimeSpan.FromSeconds(8)) { RestoreTray(); return; }
                    history.Record(-1);
                    if(recording!=null) recording.Mark();
                    Sidebar();
                    if(page==4) Render(false);
                    tray.Text="Nabız · " + L.T("Stutter marked");
                });
                trayMenu.Items.Add(L.T("Diagnostics"),null,delegate { RestoreTray(); OpenDiagnosis(); });
                trayMenu.Items.Add(L.T("Exit"),null,delegate { RestoreTray(); Window.Close(); });
                tray.ContextMenuStrip=trayMenu;
                tray.Text="Nabız · "+(recording!=null?L.T("Recording"):L.T("Live monitoring"));
                tray.Visible=true;
                Window.Hide();
            }
            catch (Exception) { ReleaseTray(); Window.Show(); Tell(L.T("Tray unavailable.")); }
        }

        private void ReleaseTray()
        {
            if(tray!=null) { tray.Visible=false; tray.Dispose(); tray=null; }
            if(trayMenu!=null) { trayMenu.Dispose(); trayMenu=null; }
            if(trayIcon!=null) { trayIcon.Dispose(); trayIcon=null; }
        }
    }
}

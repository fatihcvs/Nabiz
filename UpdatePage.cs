using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Nabiz
{
    internal partial class MainWindow
    {
        private readonly DispatcherTimer updateClock = new DispatcherTimer();
        internal byte[] PendingSetup { get; private set; }
        private Updates offered;
        private bool automatic = AutoEnabled(), dismissed, downloading;
        private enum UpdateState { Idle, Checking, Current, Ready, Failed }
        private UpdateState updateState;

        internal static bool AutoEnabled()
        {
            string path = Preferences.FileName("updates");
            try { return File.ReadAllText(path).Trim() == "on"; }
            catch (FileNotFoundException) { return true; }
            catch (DirectoryNotFoundException) { return true; }
            catch (Exception) { return false; }
        }

        internal void EnableUpdates()
        {
            updateClock.Interval = TimeSpan.FromSeconds(12);
            updateClock.Tick += delegate
            {
                updateClock.Interval = TimeSpan.FromHours(12);
                if (automatic && !closing) CheckUpdates(false);
            };
            Window.Closed += delegate { updateClock.Stop(); };
            if (automatic) updateClock.Start();
        }

        private void UpdatePanel()
        {
            string state = updateState == UpdateState.Checking ? L.T("Checking for updates…") :
                updateState == UpdateState.Failed ? L.T("Update check failed. Try again later.") :
                updateState == UpdateState.Ready ? L.F("Nabız {0} is available",offered.Tag) :
                updateState == UpdateState.Current ? L.T("You have the latest release.") : L.T("Updates");
            var check = Ui.Button(L.T("Check for updates"),delegate { CheckUpdates(true); },"\uE72C",true);
            check.IsEnabled = !downloading && updateState != UpdateState.Checking;
            var enable = new CheckBox { IsChecked = automatic, Content = Ui.Text(L.T("Check automatically"),14,Ui.White,true), IsEnabled = !downloading };
            enable.Click += delegate
            {
                bool next = enable.IsChecked == true;
                if (!Preferences.Save("updates",new[]{next ? "on" : "off"}))
                {
                    enable.IsChecked = automatic;
                    Tell(L.T("Could not save settings."));
                    return;
                }
                automatic = next;
                if (!automatic) updateClock.Stop();
                else { updateClock.Interval = TimeSpan.FromSeconds(5); updateClock.Start(); }
            };
            var releaseLink = Ui.Button(L.T("Release notes"),delegate { Launch(Updates.Home + "/releases/latest"); },"\uE8A7",false,true);
            var controls = Ui.Stack(Ui.Pair(Ui.Paragraph(state,16,Ui.Mint),check),
                Ui.Space(Ui.Pair(enable,releaseLink),0,7),
                Ui.Space(Ui.Paragraph(L.T("Checks GitHub on startup and every 12 hours while open. Downloads only when you choose to update."),13),0,7));
            content.Children.Add(Ui.Space(Ui.Box(controls,"#142832",18,14,"#284B54"),0,0,0,14));
        }

        private async void CheckUpdates(bool manual)
        {
            if (updateState == UpdateState.Checking || closing || downloading || working) return;
            updateState = UpdateState.Checking;
            if (page == 5) Render(false);
            try
            {
                var next = await Task.Run(() => Updates.Check(Updates.Current));
                if (closing) return;
                if (manual || offered == null || next == null || offered.Tag != next.Tag) dismissed = false;
                offered = next;
                updateState = offered == null ? UpdateState.Current : UpdateState.Ready;
            }
            catch (Exception) { updateState = UpdateState.Failed; offered = null; }
            if (closing) return;
            DrawUpdateNotice();
            if (page == 5) Render(false);
        }

        private void DrawUpdateNotice()
        {
            var bar = (StackPanel)Window.FindName("UpdateNotice");
            bar.Children.Clear();
            if (offered == null || dismissed) return;
            var message = Ui.Paragraph(downloading ? L.T("Downloading and verifying Setup…") :
                L.F("Nabız {0} is available",offered.Tag),15,Ui.Mint);
            var later = Ui.Button(L.T("Later"),delegate { dismissed = true; DrawUpdateNotice(); }, "",false,true);
            var install = Ui.Button(L.T("Update now"),GetUpdate,"\uE896",true);
            var buttons = Ui.Inline(later,Ui.Space(install,12));
            if (downloading) buttons.Visibility = Visibility.Collapsed;
            bar.Children.Add(Ui.Space(Ui.Box(Ui.Pair(message,buttons),"#153332",12,12,"#306155"),0,0,0,12));
        }

        private async void GetUpdate()
        {
            var version = offered;
            if (closing || downloading || version == null || updateState == UpdateState.Checking) return;
            if (applyingPackage || vaultBusy) {Tell(L.T("Wait until the update finishes."));return;}
            if (recording != null) { Tell(L.T("Stop recording before updating.")); return; }
            if (working || scanning || inspecting || duplicateJob != null || indexing != null || careJob != null)
            {
                Tell(L.T("Finish scanning or file operations before updating."));
                return;
            }
            if (!Confirm(L.T("Update now"), L.F("Download and verify {0}, then install it and restart Nabız? Unsaved session data will be lost.",version.Tag))) return;
            bool ok = false;
            try
            {
                working = downloading = true;
                DrawUpdateNotice();
                actions.IsEnabled = content.IsEnabled = menu.IsEnabled = sideBottom.IsEnabled = false;
                PendingSetup = await Task.Run(() => version.Download());
                ok = true;
            }
            catch (Exception) { PendingSetup = null; }
            finally
            {
                working = downloading = false;
                actions.IsEnabled = content.IsEnabled = menu.IsEnabled = sideBottom.IsEnabled = true;
                DrawUpdateNotice();
            }
            if (!ok) { Tell(L.T("Download or verification failed. Nothing was installed.")); return; }
            Window.Close();
            if (!closing) PendingSetup = null;
        }
    }
}

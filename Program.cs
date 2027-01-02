using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;

[assembly: AssemblyTitle("Nabız")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
[assembly: AssemblyProduct("Nabız")]
[assembly: AssemblyVersion("1.7.0.0")]
[assembly: AssemblyFileVersion("1.7.0.0")]
[assembly: AssemblyInformationalVersion("1.7.0")]
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
namespace Nabiz
{
    internal static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            if(args.Length!=0 && args[0]=="--install-driver"){
                Environment.ExitCode=DriverWorker.Run(args);
                return;
            }
            bool first;
            byte[] setup = null;
            using (var mutex = new Mutex(true, @"Local\NabizDesktopStable", out first))
            {
                if (!first) { MessageBox.Show(L.T("Nabız is already open. Select it on the taskbar."), "Nabız"); return; }
                try
                {
                    var application = new Application();
                    var ui = new MainWindow();
                    ui.EnableUpdates();
                    application.Run(ui.Window);
                    setup = ui.PendingSetup;
                }
                catch (Exception ex) { MessageBox.Show(L.T("Nabız could not start.\\n") + ex.GetBaseException().Message, "Nabız"); }
            }
            if (setup != null)
                try { using (Updates.Launch(setup)) { } }
                catch { MessageBox.Show(L.T("Could not start Setup. Download it from GitHub.") + "\n" + Updates.Home + "/releases/latest", "Nabız"); }
        }
    }

    internal partial class MainWindow
    {
        internal readonly Window Window;
        private readonly StackPanel menu, sideBottom, content, actions;
        private readonly ScrollViewer scroll;
        private readonly TextBlock heading, statusText, statusTime;
        private readonly StackPanel statusPanel;
        private string[] pages { get { return new[] { L.T("Overview"), L.T("Cleanup"), L.T("Focus mode"), L.T("Applications"), L.T("Event log"), L.T("About"), L.T("Disk map"), L.T("Duplicates"), L.T("Maintenance"), L.T("Diagnostics"), L.T("Drivers"), L.T("Software") }; } }
        private readonly ProtectedFolders protection = new ProtectedFolders();
        private readonly string[] glyphs = { "\uE80F", "\uEA99", "\uE9D9", "\uE71D", "\uE81C", "\uE946", "\uEDA2", "\uE8C8", "\uE9D5", "\uE9D2", "\uE950", "\uE895" };
        private readonly History history = new History();
        private readonly FocusSession focus = new FocusSession();
        private readonly DispatcherTimer clock = new DispatcherTimer();
        private readonly CancellationTokenSource stopped = new CancellationTokenSource();
        private int page;
        private bool technical, samplingError, working, closing;
        private string notification;
        private Action refresh;

        public MainWindow()
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Shell.xaml"))
                Window = (Window)XamlReader.Load(stream);
            Window.Title = "Nabız 1.7";
            var area = SystemParameters.WorkArea;
            Window.MinWidth = Math.Min(Window.MinWidth, area.Width);
            Window.MinHeight = Math.Min(Window.MinHeight, area.Height);
            Window.Width = Math.Min(Window.Width, area.Width);
            Window.Height = Math.Min(Window.Height, area.Height);
            double scale = Math.Min(1.0, Math.Min(area.Width / 974, area.Height / 664));
            if (scale < 1) ((Grid)Window.FindName("Root")).LayoutTransform = new ScaleTransform(scale, scale);
            menu = (StackPanel)Window.FindName("Menu");
            sideBottom = (StackPanel)Window.FindName("SideBottom");
            heading = (TextBlock)Window.FindName("Heading");
            statusText = Ui.Text(L.T("Starting monitor"), 13, Ui.Mint, true);
            statusTime = Ui.Text(L.T("Waiting for first sample"), 12, Ui.Dim);
            statusPanel = Ui.Space(Ui.Inline(Ui.Space(Ui.Icon("\uE9D9", 19, Ui.Mint), 0, 0, 11),
                Ui.Stack(statusText, Ui.Space(statusTime, 0, 4))), 12, 5);
            content = (StackPanel)Window.FindName("ContentStack");
            actions = (StackPanel)Window.FindName("Actions");
            scroll = (ScrollViewer)Window.FindName("Scroll");
            var caption = (StackPanel)Window.FindName("Caption");
            caption.Children.Add(CaptionButton("\uE708", L.T("Switch theme"), ToggleTheme));
            caption.Children.Add(CaptionButton("\uE74B", L.T("Hide in tray"), HideToTray));
            Action maximize = delegate { Window.WindowState = Window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; };
            var max = CaptionButton("\uE922", L.T("Resize"), maximize);
            caption.Children.Add(CaptionButton("\uE921", L.T("Minimize"), delegate { Window.WindowState = WindowState.Minimized; }));
            caption.Children.Add(max);
            caption.Children.Add(CaptionButton("\uE8BB", L.T("Close"), Window.Close));
            Window.StateChanged += delegate
            {
                bool full = Window.WindowState == WindowState.Maximized;
                ((Grid)Window.FindName("Root")).Margin = new Thickness(full ? 7 : 0);
                max.Content = Ui.Icon(full ? "\uE923" : "\uE922", 12, Ui.Muted);
                if (Window.WindowState != WindowState.Minimized && refresh != null) refresh();
            };
            Window.Closing += delegate(object sender, System.ComponentModel.CancelEventArgs e)
            {
                if(applyingPackage || vaultBusy){e.Cancel=true;Tell(L.T("Wait until the update finishes."));return;}
                if (working) { e.Cancel = true; Tell(L.T("Wait for the file operation to finish before closing.")); return; }
                if (recording != null && PendingSetup == null && !Confirm(L.T("Recording"), L.T("Exit and discard this recording?"))) { e.Cancel = true; return; }
                if (focus.Active && focus.Restore() > 0 && !Confirm(L.T("Focus mode"), L.T("Some priorities could not be restored. You may need to restart those apps. Exit anyway?"))) { e.Cancel = true; return; }
                closing = true;
                stopped.Cancel();
                clock.Stop();
                ReleaseTray();
                focus.Dispose();
            };
            Window.Activated += delegate { if (page == 3 && !closing) Render(false); };
            Window.SizeChanged += delegate { SizeNavigation(); };
            bool samplingStarted=false;
            Window.Loaded += delegate
            {
                if(samplingStarted) return;
                samplingStarted=true;
                StartSampling();
            };
            clock.Interval = TimeSpan.FromSeconds(1);
            clock.Tick += delegate { UpdateStatus(); };
            SetLabels();
            ApplyPalette();
            clock.Start();
            Navigate(0);
        }

        private Button CaptionButton(string symbol, string text, Action click)
        {
            var button = Ui.Button("", click, "", false, true);
            button.Content = Ui.Icon(symbol, 12, Ui.Muted);
            button.Width = 43;
            button.Height = 31;
            button.ToolTip = text;
            System.Windows.Automation.AutomationProperties.SetName(button, text);
            return button;
        }

        private async void StartSampling()
        {
            var token = stopped.Token;
            try
            {
                await Task.Run(async delegate
                {
                    using (var sampler = new Sampler())
                    {
                        while (!token.IsCancellationRequested)
                        {
                            var watch = Stopwatch.StartNew();
                            Sample sample = null;
                            try { sample = sampler.Read(); } catch (Exception) { }
                            if (token.IsCancellationRequested) break;
                            await Window.Dispatcher.InvokeAsync(delegate
                            {
                                if (closing) return;
                                samplingError = sample == null;
                                if (sample != null)
                                {
                                    int count = history.Incidents.Count;
                                    var last = history.Incidents.FirstOrDefault();
                                    history.Add(sample);
                                    CheckAlerts(sample);
                                    RecordPoint(sample);
                                    if (count != history.Incidents.Count || history.Incidents.FirstOrDefault() != last)
                                    {
                                        Sidebar();
                                        if (page == 4) Render(false);
                                    }
                                    if (Window.IsVisible && Window.WindowState != WindowState.Minimized && refresh != null) refresh();
                                }
                                UpdateStatus();
                            });
                            await Task.Delay(Math.Max(250, 2000 - (int)watch.ElapsedMilliseconds), token);
                        }
                    }
                }, token);
            }
            catch (OperationCanceledException) { }
            catch (Exception) { if (!closing) { samplingError = true; UpdateStatus(); } }
        }

        private void UpdateStatus()
        {
            bool stale = samplingError || (history.Latest != null && DateTime.UtcNow - history.Latest.Time > TimeSpan.FromSeconds(8));
            statusText.Text = stale ? L.T("Waiting for data") : history.Latest == null ? L.T("Starting monitor") : L.T("Live monitoring");
            statusText.Foreground = Ui.Brush(stale ? Ui.Amber : Ui.Mint);
            statusTime.Text = history.Latest == null ? L.T("Preparing data") : (L.T("Last reading") + "  ") + history.Latest.Time.ToLocalTime().ToString("HH:mm:ss");
        }

        private Button Nav(int index)
        {
            bool active = index == page;
            string color = active ? Ui.Mint : Ui.Muted;
            var label = Ui.Inline(Ui.Space(Ui.Icon(glyphs[index], 18, color), 0, 0, 13), Ui.Text(pages[index], 14, color, active));
            var button = Ui.Button(pages[index], delegate { Navigate(index); });
            button.Content = label;
            if (index == 2 && focus.Active || index == 9 && recording != null) label.Children.Add(Ui.Space(Ui.Text("●", 12, index == 9 ? Ui.Amber : Ui.Mint), 7));
            if (index == 4 && history.Incidents.Count > 0) label.Children.Add(Ui.Space(Ui.Text(history.Incidents.Count.ToString(), 12, Ui.Mint, true), 9));
            button.Background = active ? (Brush)new LinearGradientBrush(Ui.Brush("#1A4849").Color, Ui.Brush("#173040").Color, 15) : Ui.Brush(Ui.Clear);
            button.Padding = new Thickness(15, 0, 5, 0);
            button.Height = Window.ActualHeight>720 ? 36 : 30;
            button.HorizontalContentAlignment = HorizontalAlignment.Left;
            return Ui.Space(button, 0, 0, 0, 2);
        }

        private void SizeNavigation()
        {
            var height=Window.ActualHeight>720?36:30;
            foreach(var b in menu.Children.OfType<Button>().Take(11)) b.Height=height;
        }
        private void Sidebar()
        {
            menu.Children.Clear();
            sideBottom.Children.Clear();
            foreach (var index in new[] { 0, 9, 8, 6, 1, 7, 10, 11, 3, 2, 4 }) menu.Children.Add(Nav(index));
            var mark = Ui.Button(L.T("Mark stutter"), Mark, "\uE7C1");
            mark.Padding = new Thickness(5, 11, 5, 11);
            mark.ToolTip = L.T("Log peak readings from the last 30 seconds");
            menu.Children.Add(Ui.Space(mark, 0, 9));
            sideBottom.Children.Add(Nav(5));
            sideBottom.Children.Add(LanguageButton());
            sideBottom.Children.Add(Ui.Rule());
            sideBottom.Children.Add(statusPanel);
        }

        private void Mark()
        {
            if (history.Latest == null || DateTime.UtcNow - history.Latest.Time > TimeSpan.FromSeconds(8))
            {
                Tell(L.T("Waiting for a fresh sample. Try again in a few seconds.")); return;
            }
            history.Record(-1);
            if (recording != null) recording.Mark();
            if (page == 9 && labTab == 1 && recording != null) Render(false);
            else {eventTab=0;Navigate(4);}
        }
        internal void Navigate(int index)
        {
            if (working) return;
            if (page == 8 && index != 8) includeNames = false;
            if (index == 9 && page != 9 && labTab == 0) CaptureRecent();
            notification = null;
            if(page!=index){preview=null;Transition();}
            page = index;
            if(page==10 && localDrivers==null && !readingDrivers){ scroll.ScrollToHome();ReadDrivers();return; }
            if (page == 8 && care == null && careJob == null) { StartCare(); return; }
            Render(true);
        }

        private void Render(bool reset)
        {
            if (closing) return;
            refresh = null;
            Sidebar();
            heading.Text = pages[page];
            actions.Children.Clear();
            content.Children.Clear();
            if (notification != null) content.Children.Add(Ui.Space(Ui.Box(Ui.Paragraph(notification, 14, Ui.Mint), "#182F30", 13, 12, "#27544D"), 0, 0, 0, 16));
            switch (page)
            {
                case 0: Dashboard(); break;
                case 1: CleanPage(); break;
                case 2: FocusPage(); break;
                case 3: ApplicationPage(); break;
                case 4: ActivityPage(); break;
                case 5: AboutPage(); break;
                case 6: SpacePage(); break;
                case 7: DuplicatePage(); break;
                case 8: CarePage(); break;
                case 9: LabPage(); break;
                case 10: DriversPage();break;
                case 11: SoftwarePage();break;
            }
            if (reset) scroll.ScrollToHome();
            if (refresh != null) refresh();
        }

        private void Tell(string text) { MessageBox.Show(Window, text, "Nabız", MessageBoxButton.OK, MessageBoxImage.Information); }
        private bool Confirm(string title, string message)
        {
            return MessageBox.Show(Window, message, title, MessageBoxButton.YesNo, MessageBoxImage.Question,
                MessageBoxResult.No) == MessageBoxResult.Yes;
        }

        private void Launch(string target)
        {
            try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
            catch (Exception) { Tell(L.T("Open this page from Windows Settings.")); }
        }

        private Border Switch(string[] labels, int selected, Action<int> choose)
        {
            var row = Ui.Inline();
            for (int i = 0; i < labels.Length; i++)
            {
                int index = i;
                var button = Ui.Button(labels[i], delegate { choose(index); });
                button.Content = Ui.Text(labels[i], 13, selected == i ? Ui.Ink : Ui.Muted, true);
                button.Background = Ui.Brush(selected == i ? Ui.Mint : Ui.Clear);
                button.Padding = new Thickness(16, 6, 16, 7);
                row.Children.Add(button);
            }
            return Ui.Box(row, "#161B26", 3, 12);
        }
    }
}

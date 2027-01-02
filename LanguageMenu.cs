using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Nabiz
{
    internal partial class MainWindow
    {
        private Button LanguageButton()
        {
            var list = Ui.Stack();
            var popup = new Popup
            {
                Placement = PlacementMode.Top, AllowsTransparency = true, StaysOpen = false,
                Child = Ui.Box(list, "#202A3A", 6, 12, "#38485F")
            };
            var button = Ui.Button(L.Names[L.Index], delegate { popup.IsOpen = true; }, "\uE774");
            button.Content = Ui.Pair(Ui.Inline(Ui.Space(Ui.Icon("\uE774", 16, Ui.Muted), 0, 0, 10), Ui.Text(L.Names[L.Index], 14, Ui.White, true)), Ui.Icon("\uE70E", 11, Ui.Muted));
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            button.Background = Ui.Brush("#1B2433");
            button.ToolTip = L.T("Language");
            button.Height = 37;
            button.Padding = new Thickness(14, 2, 12, 2);
            button.IsEnabled = !working;
            popup.PlacementTarget = button;
            button.Tag = popup;
            popup.VerticalOffset = -4;
            for (int i = 0; i < L.Codes.Length; i++)
            {
                int code = i;
                var option = Ui.Button(L.Names[i], delegate
                {
                    popup.IsOpen = false;
                    ChangeLanguage(code);
                });
                option.Content = Ui.Pair(Ui.Text(L.Names[i], 14, code == L.Index ? Ui.Mint : Ui.White, true),
                    Ui.Icon(i == L.Index ? "\uE73E" : "", 14, Ui.Mint));
                option.Style = (Style)Window.FindResource(typeof(Button));
                option.Width = 170;
                option.Background = Ui.Brush(code == L.Index ? "#203C40" : Ui.Clear);
                option.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                list.Children.Add(option);
            }
            popup.Opened += delegate { ((Button)list.Children[L.Index]).Focus(); };
            list.PreviewKeyDown += (sender,args) => { if (args.Key == Key.Escape) popup.IsOpen = false; };
            return button;
        }

        private void ChangeLanguage(int code)
        {
            if (working || code == L.Index) return;
            if (!L.Select(code)) { Tell(L.T("Could not save settings.")); return; }
            notification = spaceNotice = null;
            UpdateStatus();
            SetLabels();
            DrawUpdateNotice();
            Render(true);
        }

        private void SetLabels()
        {
            Window.Title = "Nabız 1.7 · " + L.Names[L.Index];
            var controls = (StackPanel)Window.FindName("Caption");
            var labels = new[] { L.T("Switch theme"), L.T("Hide in tray"), L.T("Minimize"), L.T("Resize"), L.T("Close") };
            for (int i = 0; i < labels.Length; i++)
            {
                var item = (Button)controls.Children[i];
                item.ToolTip = labels[i];
                System.Windows.Automation.AutomationProperties.SetName(item, labels[i]);
            }
        }
    }
}

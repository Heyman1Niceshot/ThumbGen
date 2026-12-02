using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ThumbGen
{
    /// <summary>
    /// One place to enter the free API keys. Everything the user has to do is clickable AND copyable:
    /// links (Open + Copy link), keys (Paste, Copy, Test), and every message can be selected and copied.
    /// </summary>
    public partial class ApiKeysWindow : Window
    {
        private class Row
        {
            public ApiKeyService Service;
            public TextBox KeyBox;
            public TextBox Result;
            public Border Container;
        }

        private readonly List<Row> m_Rows = new List<Row>();

        public ApiKeysWindow()
        {
            InitializeComponent();
            foreach (ApiKeyService _s in ApiKeys.Services)
            {
                RowsPanel.Children.Add(BuildRow(_s));
            }
        }

        /// <summary>Opens the window; if serviceId is given, scrolls to it and puts the cursor in its key box.</summary>
        public static bool? ShowFor(Window owner, string serviceId)
        {
            ApiKeysWindow _w = new ApiKeysWindow();
            if (owner != null && owner.IsVisible)
            {
                _w.Owner = owner;
            }
            if (!string.IsNullOrEmpty(serviceId))
            {
                _w.Loaded += delegate
                {
                    Row _r = _w.m_Rows.FirstOrDefault(x => x.Service.Id == serviceId);
                    if (_r != null)
                    {
                        _r.Container.BringIntoView();
                        _r.Container.BorderBrush = Brushes.SteelBlue;
                        _r.Container.BorderThickness = new Thickness(2);
                        _r.KeyBox.Focus();
                    }
                };
            }
            return _w.ShowDialog();
        }

        // read-only, borderless TextBox: looks like text but can be selected and copied
        private static TextBox CopyableText(string text, bool wrap)
        {
            return new TextBox
            {
                Text = text,
                IsReadOnly = true,
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
                Padding = new Thickness(0),
                Margin = new Thickness(0, 1, 0, 1)
            };
        }

        private static Button SmallButton(string text, RoutedEventHandler click)
        {
            Button _b = new Button { Content = text, Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(8, 1, 8, 1), MinWidth = 70 };
            if (click != null)
            {
                _b.Click += click;
            }
            return _b;
        }

        private static void SetClipboard(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return;
            }
            // the clipboard can be briefly locked by other programs
            for (int i = 0; i < 5; i++)
            {
                try
                {
                    Clipboard.SetText(text);
                    return;
                }
                catch
                {
                    Thread.Sleep(50);
                }
            }
        }

        private UIElement BuildRow(ApiKeyService service)
        {
            Row _row = new Row { Service = service };
            StackPanel _p = new StackPanel { Margin = new Thickness(10) };

            // title + status
            DockPanel _title = new DockPanel();
            TextBlock _status = new TextBlock { FontWeight = FontWeights.Bold, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(_status, Dock.Right);
            _title.Children.Add(_status);
            _title.Children.Add(new TextBlock { Text = service.Name, FontSize = 14, FontWeight = FontWeights.Bold });
            _p.Children.Add(_title);
            _p.Children.Add(CopyableText(service.WhatItAdds, true));

            // sign-up link: selectable text + Open + Copy link
            DockPanel _link = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            StackPanel _linkButtons = new StackPanel { Orientation = Orientation.Horizontal };
            _linkButtons.Children.Add(SmallButton("Open", delegate { Helpers.OpenUrlInBrowser(service.SignUpUrl); }));
            _linkButtons.Children.Add(SmallButton("Copy link", delegate { SetClipboard(service.SignUpUrl); }));
            DockPanel.SetDock(_linkButtons, Dock.Right);
            _link.Children.Add(_linkButtons);
            _link.Children.Add(new TextBlock { Text = "Get a key: ", VerticalAlignment = VerticalAlignment.Center });
            TextBox _url = new TextBox { Text = service.SignUpUrl, IsReadOnly = true, VerticalAlignment = VerticalAlignment.Center, Foreground = Brushes.Blue };
            _link.Children.Add(_url);
            _p.Children.Add(_link);

            // numbered steps (copyable)
            _p.Children.Add(CopyableText(string.Join(Environment.NewLine,
                service.Steps.Select((s, i) => string.Format("{0}. {1}", i + 1, s)).ToArray()), true));

            // a value the steps ask the user to paste on the sign-up page (e.g. a redirect URI)
            if (!string.IsNullOrEmpty(service.CopyHelper))
            {
                DockPanel _helper = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
                Button _copyHelper = SmallButton("Copy", delegate { SetClipboard(service.CopyHelper); });
                DockPanel.SetDock(_copyHelper, Dock.Right);
                _helper.Children.Add(_copyHelper);
                _helper.Children.Add(new TextBlock { Text = "Value to paste: ", VerticalAlignment = VerticalAlignment.Center });
                _helper.Children.Add(new TextBox { Text = service.CopyHelper, IsReadOnly = true, FontFamily = new FontFamily("Consolas"), VerticalAlignment = VerticalAlignment.Center });
                _p.Children.Add(_helper);
            }

            // key box + Paste / Copy / Test / Clear
            DockPanel _keyLine = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            StackPanel _keyButtons = new StackPanel { Orientation = Orientation.Horizontal };
            _row.KeyBox = new TextBox { Text = ApiKeys.Get(service.Id) ?? string.Empty, VerticalAlignment = VerticalAlignment.Center, FontFamily = new FontFamily("Consolas") };
            _row.Result = CopyableText(string.Empty, true);
            _keyButtons.Children.Add(SmallButton("Paste", delegate
            {
                try
                {
                    if (Clipboard.ContainsText())
                    {
                        _row.KeyBox.Text = ApiKeys.Clean(Clipboard.GetText());
                    }
                }
                catch { }
            }));
            _keyButtons.Children.Add(SmallButton("Copy", delegate { SetClipboard(ApiKeys.Clean(_row.KeyBox.Text)); }));
            Button _test = SmallButton("Test key", null);
            _test.Click += delegate { TestRow(_row, _status, _test); };
            _keyButtons.Children.Add(_test);
            _keyButtons.Children.Add(SmallButton("Clear", delegate { _row.KeyBox.Text = string.Empty; }));
            DockPanel.SetDock(_keyButtons, Dock.Right);
            _keyLine.Children.Add(_keyButtons);
            _keyLine.Children.Add(new TextBlock { Text = "Your key: ", VerticalAlignment = VerticalAlignment.Center });
            _keyLine.Children.Add(_row.KeyBox);
            _p.Children.Add(_keyLine);
            _p.Children.Add(_row.Result);

            // trim pasted keys right away
            _row.KeyBox.LostFocus += delegate { _row.KeyBox.Text = ApiKeys.Clean(_row.KeyBox.Text); };
            _row.KeyBox.TextChanged += delegate { UpdateStatus(_row, _status, null); };
            UpdateStatus(_row, _status, null);

            _row.Container = new Border
            {
                Child = _p,
                BorderBrush = Brushes.LightGray,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Margin = new Thickness(0, 0, 0, 10)
            };
            m_Rows.Add(_row);
            return _row.Container;
        }

        private static void UpdateStatus(Row row, TextBlock status, bool? works)
        {
            if (string.IsNullOrEmpty(ApiKeys.Clean(row.KeyBox.Text)))
            {
                status.Text = "Not set";
                status.Foreground = Brushes.Gray;
            }
            else if (works == true)
            {
                status.Text = "Working";
                status.Foreground = Brushes.Green;
            }
            else if (works == false)
            {
                status.Text = "Invalid";
                status.Foreground = Brushes.Red;
            }
            else
            {
                status.Text = "Not tested";
                status.Foreground = Brushes.DarkGoldenrod;
            }
        }

        private void TestRow(Row row, TextBlock status, Button testButton)
        {
            string _key = ApiKeys.Clean(row.KeyBox.Text);
            row.KeyBox.Text = _key;
            row.Result.Foreground = Brushes.Gray;
            row.Result.Text = "Testing...";
            testButton.IsEnabled = false;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string _error = ApiKeys.Test(row.Service, _key);
                Dispatcher.BeginInvoke((Action)delegate
                {
                    testButton.IsEnabled = true;
                    if (_error == null)
                    {
                        row.Result.Foreground = Brushes.Green;
                        row.Result.Text = "Works! Click Save to keep it.";
                        UpdateStatus(row, status, true);
                    }
                    else
                    {
                        row.Result.Foreground = Brushes.Red;
                        row.Result.Text = "Did not work: " + _error;
                        UpdateStatus(row, status, false);
                    }
                });
            });
        }

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                ApiKeys.SetAll(m_Rows.ToDictionary(x => x.Service.Id, x => x.KeyBox.Text));
                DialogResult = true;
            }
            catch (Exception ex)
            {
                // copyable error message
                Window _err = new Window
                {
                    Title = "Could not save keys",
                    Owner = this,
                    Width = 520,
                    Height = 200,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner,
                    Content = new TextBox { Text = "Could not write " + ApiKeys.FilePath + Environment.NewLine + ex.Message, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(10) }
                };
                _err.ShowDialog();
            }
        }
    }
}

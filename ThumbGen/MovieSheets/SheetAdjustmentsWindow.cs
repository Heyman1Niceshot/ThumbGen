using System;
using System.Collections.Generic;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Xml;
using ThumbGen.MovieSheets;
using ThumbGen.Renderer;

namespace ThumbGen
{
    /// <summary>
    /// "Sheet text adjustments": per-template font size / position / box size for every text field,
    /// a live preview with long sample text, overlapping fields outlined in red, and Reset buttons.
    /// Saved in SheetAdjustments\&lt;template&gt;.xml; the template itself is never modified.
    /// </summary>
    public class SheetAdjustmentsWindow : Window
    {
        private class Field
        {
            public string Name;
            public string Text;        // template text (tokens)
            public int X, Y, W, H;     // template box
            public string Font;
            public bool AutoSize, Multiline;
            public TextAdjustment Adj;

            public override string ToString()
            {
                string _t = string.IsNullOrEmpty(Text) ? string.Empty : Text.Length > 28 ? Text.Substring(0, 28) + "..." : Text;
                return string.Format("{0}{1}   {2}", Adj != null && !Adj.IsEmpty ? "* " : string.Empty, Name, _t);
            }
        }

        private readonly ComboBox m_Templates = new ComboBox { MinWidth = 260, Margin = new Thickness(5, 0, 10, 0) };
        private readonly ListBox m_Fields = new ListBox { MinWidth = 260 };
        private readonly Image m_Preview = new Image { Stretch = Stretch.Fill };
        private readonly Canvas m_Overlay = new Canvas();
        private readonly Grid m_Sheet = new Grid();
        private readonly TextBlock m_Status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
        private readonly TextBox m_FontSize = new TextBox { Width = 50, VerticalContentAlignment = VerticalAlignment.Center };
        private readonly ComboBox m_Step = new ComboBox { Width = 55 };
        private readonly ComboBox m_Shrink = new ComboBox { Width = 140 };
        private readonly TextBox m_SampleTitle = new TextBox { MinWidth = 260 };
        private readonly StackPanel m_Editor = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };

        private string m_TemplatePath;
        private List<Field> m_List = new List<Field>();
        private bool m_Loading;

        public SheetAdjustmentsWindow()
        {
            Title = "Sheet text adjustments";
            Width = 1200;
            Height = 780;
            MinWidth = 900;
            MinHeight = 560;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ResizeMode = ResizeMode.CanResizeWithGrip;
            BuildUi();
            LoadTemplates();
        }

        private static Button Btn(string text, RoutedEventHandler click, string tip)
        {
            Button _b = new Button { Content = text, Margin = new Thickness(3), Padding = new Thickness(8, 2, 8, 2), MinWidth = 32, ToolTip = tip };
            _b.Click += click;
            return _b;
        }

        private void BuildUi()
        {
            DockPanel _root = new DockPanel { Margin = new Thickness(10) };

            // top: template + global option
            StackPanel _top = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            _top.Children.Add(new TextBlock { Text = "Template:", VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.Bold });
            _top.Children.Add(m_Templates);
            CheckBox _shrinkAll = new CheckBox
            {
                Content = "Shrink text that does not fit its box (all templates)",
                VerticalAlignment = VerticalAlignment.Center,
                IsChecked = FileManager.Configuration.Options.ShrinkSheetTextToFit
            };
            _shrinkAll.Checked += delegate { FileManager.Configuration.Options.ShrinkSheetTextToFit = true; Refresh(); };
            _shrinkAll.Unchecked += delegate { FileManager.Configuration.Options.ShrinkSheetTextToFit = false; Refresh(); };
            _top.Children.Add(_shrinkAll);
            DockPanel.SetDock(_top, Dock.Top);
            _root.Children.Add(_top);

            // bottom: help + buttons
            DockPanel _bottom = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
            StackPanel _buttons = new StackPanel { Orientation = Orientation.Horizontal };
            _buttons.Children.Add(Btn("Reset all fields", delegate { ResetAll(); }, "Removes all your changes for this template"));
            _buttons.Children.Add(Btn("Save", delegate { SaveCurrent(); m_Status.Text = "Saved. New movie sheets made with this template use these settings."; }, "Saves the changes for this template"));
            _buttons.Children.Add(Btn("Close", delegate { Close(); }, null));
            DockPanel.SetDock(_buttons, Dock.Right);
            _bottom.Children.Add(_buttons);
            _bottom.Children.Add(new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                Foreground = Brushes.DimGray,
                VerticalAlignment = VerticalAlignment.Center,
                Text = "Pick a text field on the left (or click its box in the preview) and change its size or position. " +
                       "Red boxes overlap another text field; orange text does not fit its box. Your template file is never changed."
            });
            DockPanel.SetDock(_bottom, Dock.Bottom);
            _root.Children.Add(_bottom);

            // left: fields + editor
            DockPanel _left = new DockPanel { Width = 330, Margin = new Thickness(0, 0, 10, 0) };
            StackPanel _sample = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
            _sample.Children.Add(new TextBlock { Text = "Sample title for the preview:" });
            m_SampleTitle.Text = "The Lord of the Rings: The Fellowship of the Ring - Extended Edition";
            m_SampleTitle.LostFocus += delegate { Refresh(); };
            m_SampleTitle.KeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Enter) Refresh(); };
            _sample.Children.Add(m_SampleTitle);
            DockPanel.SetDock(_sample, Dock.Top);
            _left.Children.Add(_sample);
            BuildEditor();
            DockPanel.SetDock(m_Editor, Dock.Bottom);
            _left.Children.Add(m_Editor);
            _left.Children.Add(m_Fields);
            DockPanel.SetDock(_left, Dock.Left);
            _root.Children.Add(_left);

            // right: preview (scaled), overlay with the text boxes
            m_Sheet.Children.Add(m_Preview);
            m_Sheet.Children.Add(m_Overlay);
            StackPanel _right = new StackPanel();
            _right.Children.Add(new Viewbox { Child = m_Sheet, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.Both, MaxHeight = 560 });
            _right.Children.Add(m_Status);
            _root.Children.Add(_right);

            m_Templates.SelectionChanged += delegate { LoadTemplate(); };
            m_Fields.SelectionChanged += delegate { ShowField(); DrawOverlay(); };
            Content = _root;
        }

        private void BuildEditor()
        {
            foreach (int _s in new[] { 1, 5, 10, 25 })
            {
                m_Step.Items.Add(_s);
            }
            m_Step.SelectedIndex = 1;
            m_Shrink.Items.Add("Shrink: as option");
            m_Shrink.Items.Add("Shrink: always");
            m_Shrink.Items.Add("Shrink: never");
            m_Shrink.SelectedIndex = 0;

            StackPanel _font = new StackPanel { Orientation = Orientation.Horizontal };
            _font.Children.Add(new TextBlock { Text = "Font size:", Width = 70, VerticalAlignment = VerticalAlignment.Center });
            _font.Children.Add(Btn("-", delegate { ChangeFont(-1); }, "Smaller"));
            _font.Children.Add(m_FontSize);
            _font.Children.Add(Btn("+", delegate { ChangeFont(+1); }, "Bigger"));
            m_FontSize.LostFocus += delegate { SetFontFromBox(); };
            m_FontSize.KeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Enter) SetFontFromBox(); };
            m_Editor.Children.Add(_font);

            StackPanel _move = new StackPanel { Orientation = Orientation.Horizontal };
            _move.Children.Add(new TextBlock { Text = "Move:", Width = 70, VerticalAlignment = VerticalAlignment.Center });
            _move.Children.Add(Btn("←", delegate { Nudge(-1, 0, 0, 0); }, "Left"));
            _move.Children.Add(Btn("→", delegate { Nudge(1, 0, 0, 0); }, "Right"));
            _move.Children.Add(Btn("↑", delegate { Nudge(0, -1, 0, 0); }, "Up"));
            _move.Children.Add(Btn("↓", delegate { Nudge(0, 1, 0, 0); }, "Down"));
            _move.Children.Add(new TextBlock { Text = " step ", VerticalAlignment = VerticalAlignment.Center });
            _move.Children.Add(m_Step);
            m_Editor.Children.Add(_move);

            StackPanel _size = new StackPanel { Orientation = Orientation.Horizontal };
            _size.Children.Add(new TextBlock { Text = "Box:", Width = 70, VerticalAlignment = VerticalAlignment.Center });
            _size.Children.Add(Btn("narrower", delegate { Nudge(0, 0, -1, 0); }, null));
            _size.Children.Add(Btn("wider", delegate { Nudge(0, 0, 1, 0); }, null));
            _size.Children.Add(Btn("shorter", delegate { Nudge(0, 0, 0, -1); }, null));
            _size.Children.Add(Btn("taller", delegate { Nudge(0, 0, 0, 1); }, null));
            m_Editor.Children.Add(_size);

            StackPanel _misc = new StackPanel { Orientation = Orientation.Horizontal };
            _misc.Children.Add(new TextBlock { Text = "", Width = 70 });
            _misc.Children.Add(m_Shrink);
            _misc.Children.Add(Btn("Reset this field", delegate { ResetField(); }, "Back to the template's settings"));
            m_Shrink.SelectionChanged += delegate
            {
                Field _f = m_Fields.SelectedItem as Field;
                if (_f == null || m_Loading) return;
                Adj(_f).Shrink = m_Shrink.SelectedIndex == 1 ? true : m_Shrink.SelectedIndex == 2 ? (bool?)false : null;
                Refresh();
            };
            m_Editor.Children.Add(_misc);
        }

        // ---------- data ----------

        private void LoadTemplates()
        {
            string _folder = FileManager.GetTemplatesFolder();
            if (Directory.Exists(_folder))
            {
                foreach (string _dir in Directory.GetDirectories(_folder).OrderBy(x => x))
                {
                    string _xml = System.IO.Path.Combine(_dir, "Template.xml");
                    if (File.Exists(_xml))
                    {
                        m_Templates.Items.Add(new ComboBoxItem { Content = TemplateItem.GetTemplateName(_xml), Tag = _xml });
                    }
                }
            }
            string _current = FileManager.Configuration.Options.MovieSheetsOptions.TemplateName;
            ComboBoxItem _sel = m_Templates.Items.Cast<ComboBoxItem>().FirstOrDefault(x => string.Equals((string)x.Content, _current, StringComparison.OrdinalIgnoreCase));
            m_Templates.SelectedItem = _sel ?? m_Templates.Items.Cast<ComboBoxItem>().FirstOrDefault();
            if (m_Templates.Items.Count == 0)
            {
                m_Status.Text = "No templates found in " + _folder;
            }
        }

        private string TemplateName
        {
            get
            {
                ComboBoxItem _i = m_Templates.SelectedItem as ComboBoxItem;
                return _i != null ? (string)_i.Content : null;
            }
        }

        private static int Int(XmlElement e, string a)
        {
            int _v;
            return int.TryParse(e.GetAttribute(a), out _v) ? _v : 0;
        }

        private void LoadTemplate()
        {
            ComboBoxItem _i = m_Templates.SelectedItem as ComboBoxItem;
            if (_i == null)
            {
                return;
            }
            m_TemplatePath = (string)_i.Tag;
            m_List = new List<Field>();
            Dictionary<string, TextAdjustment> _adj = SheetTextFitter.Load(TemplateName);
            try
            {
                XmlDocument _d = new XmlDocument();
                _d.Load(m_TemplatePath);
                foreach (XmlElement _t in _d.SelectNodes("/Template/ImageDrawTemplate//TextElement"))
                {
                    Field _f = new Field
                    {
                        Name = _t.GetAttribute("Name"),
                        Text = _t.GetAttribute("Text"),
                        X = Int(_t, "X"), Y = Int(_t, "Y"), W = Int(_t, "Width"), H = Int(_t, "Height"),
                        Font = _t.GetAttribute("Font"),
                        AutoSize = string.Equals(_t.GetAttribute("AutoSize"), "True", StringComparison.OrdinalIgnoreCase),
                        Multiline = string.Equals(_t.GetAttribute("Multiline"), "True", StringComparison.OrdinalIgnoreCase)
                    };
                    TextAdjustment _a;
                    _f.Adj = _adj.TryGetValue(_f.Name, out _a) ? _a : null;
                    m_List.Add(_f);
                }
            }
            catch (Exception ex)
            {
                m_Status.Text = "Cannot read the template: " + ex.Message;
            }
            m_Fields.ItemsSource = null;
            m_Fields.ItemsSource = m_List;
            ShowField();
            Refresh();
        }

        private TextAdjustment Adj(Field f)
        {
            if (f.Adj == null)
            {
                f.Adj = new TextAdjustment { Name = f.Name };
            }
            return f.Adj;
        }

        private int Step
        {
            get { return m_Step.SelectedItem is int ? (int)m_Step.SelectedItem : 5; }
        }

        private double BaseFontSize(Field f)
        {
            string _fam; double _size; System.Drawing.FontStyle _st;
            return SheetTextFitter.TryParseFont(f.Font, out _fam, out _size, out _st) ? _size : 12;
        }

        private void ShowField()
        {
            Field _f = m_Fields.SelectedItem as Field;
            m_Editor.IsEnabled = _f != null;
            if (_f == null)
            {
                return;
            }
            m_Loading = true;
            m_FontSize.Text = (_f.Adj != null && _f.Adj.FontSize.HasValue ? _f.Adj.FontSize.Value : BaseFontSize(_f)).ToString("0.#", CultureInfo.InvariantCulture);
            m_Shrink.SelectedIndex = _f.Adj == null || !_f.Adj.Shrink.HasValue ? 0 : _f.Adj.Shrink.Value ? 1 : 2;
            m_Loading = false;
        }

        private void ChangeFont(int dir)
        {
            Field _f = m_Fields.SelectedItem as Field;
            if (_f == null) return;
            double _cur = _f.Adj != null && _f.Adj.FontSize.HasValue ? _f.Adj.FontSize.Value : BaseFontSize(_f);
            Adj(_f).FontSize = Math.Max(4, _cur + dir);
            ShowField();
            Refresh();
        }

        private void SetFontFromBox()
        {
            Field _f = m_Fields.SelectedItem as Field;
            double _v;
            if (_f == null || m_Loading || !double.TryParse(m_FontSize.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out _v) || _v < 4)
            {
                return;
            }
            Adj(_f).FontSize = Math.Abs(_v - BaseFontSize(_f)) < 0.01 ? (double?)null : _v;
            Refresh();
        }

        private void Nudge(int dx, int dy, int dw, int dh)
        {
            Field _f = m_Fields.SelectedItem as Field;
            if (_f == null) return;
            TextAdjustment _a = Adj(_f);
            _a.DX += dx * Step;
            _a.DY += dy * Step;
            _a.DWidth += dw * Step;
            _a.DHeight += dh * Step;
            Refresh();
        }

        private void ResetField()
        {
            Field _f = m_Fields.SelectedItem as Field;
            if (_f == null) return;
            _f.Adj = null;
            ShowField();
            Refresh();
        }

        private void ResetAll()
        {
            foreach (Field _f in m_List)
            {
                _f.Adj = null;
            }
            SaveCurrent();
            ShowField();
            Refresh();
            m_Status.Text = "All fields are back to the template's settings.";
        }

        private void SaveCurrent()
        {
            if (TemplateName == null) return;
            try
            {
                SheetTextFitter.Save(TemplateName, m_List.Select(x => x.Adj).Where(x => x != null));
            }
            catch (Exception ex)
            {
                m_Status.Text = "Could not save: " + ex.Message;
            }
        }

        // ---------- preview ----------

        private Dictionary<string, string> SampleValues()
        {
            string _title = string.IsNullOrEmpty(m_SampleTitle.Text) ? "Sample Movie" : m_SampleTitle.Text;
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "%TITLE%", _title }, { "%ORIGINALTITLE%", _title }, { "%YEAR%", "2001" }, { "%RUNTIME%", "228" },
                { "%PLOT%", "A meek Hobbit from the Shire and eight companions set out on a journey to destroy the powerful One Ring and save Middle-earth from the Dark Lord Sauron. Along the way they cross mountains, mines and forests, and the fellowship is tested again and again." },
                { "%TAGLINE%", "One ring to rule them all" },
                { "%DIRECTORS%", "Peter Jackson" }, { "%ACTORS%", "Elijah Wood, Ian McKellen, Orlando Bloom, Sean Bean, Viggo Mortensen, Cate Blanchett, Liv Tyler, Christopher Lee" },
                { "%GENRES%", "Action, Adventure, Drama, Fantasy" }, { "%STUDIOS%", "New Line Cinema, WingNut Films" }, { "%COUNTRIES%", "New Zealand, United States" },
                { "%RELEASEDATE%", "19.12.2001" }, { "%CERTIFICATION%", "PG-13" }, { "%CERTIFICATIONTEXT%", "PG-13" }, { "%MPAA%", "Rated PG-13 for epic battle sequences" },
                { "%RATING%", "8.9/10" }, { "%RATINGPERCENT%", "89" }, { "%METASCORE%", "92" }, { "%IMDBRATING%", "8.9/10" },
                { "%RT_TOMATOMETER%", "91%" }, { "%RT_AUDIENCE%", "95%" }, { "%LETTERBOXDRATING%", "4.3/5" }, { "%TRAKTRATING%", "88%" },
                { "%SEASON%", "1" }, { "%EPISODE%", "1" }, { "%EPISODETITLE%", "A Long-expected Party" }, { "%EPISODEPLOT%", "Bilbo celebrates his eleventy-first birthday." },
                { "%DURATIONTEXT%", "3h 48mn" }, { "%MOVIEFILENAME%", "The.Fellowship.of.the.Ring.2001.Extended.mkv" }, { "%MOVIEFOLDER%", _title }
            };
        }

        private string BuildPreviewXml()
        {
            XmlDocument _d = new XmlDocument();
            _d.Load(m_TemplatePath);
            XmlElement _draw = _d.SelectSingleNode("/Template/ImageDrawTemplate") as XmlElement;
            if (_draw == null)
            {
                return null;
            }
            string _dir = System.IO.Path.GetDirectoryName(m_TemplatePath).TrimEnd('\\');
            Dictionary<string, string> _values = SampleValues();
            // images whose source is still a token (cover, backdrop, stars...) are left out of the preview
            foreach (XmlElement _img in _draw.SelectNodes(".//ImageElement").Cast<XmlElement>().ToList())
            {
                string _src = _img.GetAttribute("SourceData").Replace("%PATH%", _dir);
                if (_src.Contains("%") || (_img.GetAttribute("Source") == "File" && !File.Exists(_src)))
                {
                    _img.ParentNode.RemoveChild(_img);
                }
                else
                {
                    _img.SetAttribute("SourceData", _src);
                }
            }
            foreach (XmlElement _t in _draw.SelectNodes(".//TextElement"))
            {
                string _text = _t.GetAttribute("Text");
                foreach (KeyValuePair<string, string> _v in _values)
                {
                    _text = Regex.Replace(_text, Regex.Escape(_v.Key) + "(\\{(UPPER|LOWER|TITLECASE)\\})?", m =>
                        m.Groups[2].Value == "UPPER" ? _v.Value.ToUpperInvariant() : m.Groups[2].Value == "LOWER" ? _v.Value.ToLowerInvariant() : _v.Value,
                        RegexOptions.IgnoreCase);
                }
                _text = Regex.Replace(_text, "%[A-Z0-9_]+%(\\{[A-Z]+\\})?", string.Empty);
                _t.SetAttribute("Text", _text);
            }
            return _draw.OuterXml;
        }

        private void Refresh()
        {
            if (string.IsNullOrEmpty(m_TemplatePath) || TemplateName == null)
            {
                return;
            }
            // save in memory to a temp name, so SheetTextFitter sees the current (unsaved) values
            string _tmpName = "~preview~" + TemplateName;
            try
            {
                SheetTextFitter.Save(_tmpName, m_List.Select(x => x.Adj).Where(x => x != null));
                string _xml = BuildPreviewXml();
                if (_xml == null)
                {
                    m_Status.Text = "This template has no drawing section.";
                    return;
                }
                _xml = SheetTextFitter.Apply(_xml, _tmpName, FileManager.Configuration.Options.ShrinkSheetTextToFit);
                RenderedResult _r = new TemplateRenderer().Render(_xml, ImageFormat.Png);
                BitmapImage _bmp = new BitmapImage();
                using (MemoryStream _ms = new MemoryStream(_r.Data))
                {
                    _bmp.BeginInit();
                    _bmp.CacheOption = BitmapCacheOption.OnLoad;
                    _bmp.StreamSource = _ms;
                    _bmp.EndInit();
                }
                m_Preview.Source = _bmp;
                m_Sheet.Width = _r.Width;
                m_Sheet.Height = _r.Height;
                m_LastRendered = _xml;
                DrawOverlay();
                m_Fields.Items.Refresh();
            }
            catch (Exception ex)
            {
                m_Status.Text = "Preview failed: " + ex.Message;
                Loggy.Logger.DebugException("sheet adjustments preview", ex);
            }
            finally
            {
                try
                {
                    SheetTextFitter.Save(_tmpName, new TextAdjustment[0]);
                }
                catch { }
            }
        }

        private string m_LastRendered;

        private static bool IsRealOverlap(Rect a, Rect b)
        {
            Rect _i = Rect.Intersect(a, b);
            if (_i.IsEmpty)
            {
                return false;
            }
            double _minW = Math.Min(a.Width, b.Width), _minH = Math.Min(a.Height, b.Height);
            return _i.Width > Math.Max(4, _minW * 0.12) && _i.Height > Math.Max(4, _minH * 0.3);
        }
        /// <summary>Outlines every text box: red = overlaps another text, orange = text does not fit, blue = ok, yellow = selected.</summary>
        private void DrawOverlay()
        {
            m_Overlay.Children.Clear();
            if (string.IsNullOrEmpty(m_LastRendered))
            {
                return;
            }
            XmlDocument _d = new XmlDocument();
            _d.LoadXml(m_LastRendered);
            List<KeyValuePair<string, Rect>> _boxes = new List<KeyValuePair<string, Rect>>();
            List<string> _overflow = new List<string>();
            using (System.Drawing.Bitmap _bmp = SheetTextFitter.NewMeasureBitmap())
            using (System.Drawing.Graphics _g = System.Drawing.Graphics.FromImage(_bmp))
            {
                _g.TextRenderingHint = TextRenderingHint.AntiAlias;
                    _g.PageUnit = System.Drawing.GraphicsUnit.Pixel;
                foreach (XmlElement _t in _d.SelectNodes("//TextElement"))
                {
                    string _text = _t.GetAttribute("Text");
                    if (string.IsNullOrEmpty(_text.Trim()))
                    {
                        continue;
                    }
                    string _fam; double _size; System.Drawing.FontStyle _st;
                    Rect _box = new Rect(Int(_t, "X"), Int(_t, "Y"), Math.Max(1, Int(_t, "Width")), Math.Max(1, Int(_t, "Height")));
                    if (SheetTextFitter.TryParseFont(_t.GetAttribute("Font"), out _fam, out _size, out _st))
                    {
                        bool _multi = string.Equals(_t.GetAttribute("Multiline"), "True", StringComparison.OrdinalIgnoreCase);
                        bool _auto = string.Equals(_t.GetAttribute("AutoSize"), "True", StringComparison.OrdinalIgnoreCase);
                        bool _autoText = string.Equals(_t.GetAttribute("AutoSize"), "True", StringComparison.OrdinalIgnoreCase);
                        // fixed-size boxes are drawn bigger by the renderer on scaled displays (see SheetTextFitter.FixedBoxScale)
                        using (System.Drawing.Font _f = new System.Drawing.Font(_fam, (float)(_size * (_autoText ? 1.0 : SheetTextFitter.FixedBoxScale)), _st, System.Drawing.GraphicsUnit.Point))
                        {
                            // typographic measuring: no extra padding, so labels next to values are not reported as overlapping
                            System.Drawing.StringFormat _sf = System.Drawing.StringFormat.GenericTypographic;
                            System.Drawing.SizeF _m = _multi ? _g.MeasureString(_text, _f, (int)_box.Width, _sf) : _g.MeasureString(_text, _f, int.MaxValue, _sf);
                            if (_auto)
                            {
                                // auto-size text is drawn at X/Y with the size of its text
                                _box = new Rect(_box.X, _box.Y, _m.Width, _m.Height);
                            }
                            else
                            {
                                if (!SheetTextFitter.Fits(_g, _text, _fam, _size, _st, (int)_box.Width, (int)_box.Height, _multi))
                                {
                                    _overflow.Add(_t.GetAttribute("Name"));
                                }
                                // the visible text inside the box, placed by its alignment (TopLeft ... BottomRight)
                                string _align = _t.GetAttribute("TextAlignment");
                                double _w = Math.Min(_m.Width, _box.Width), _h = Math.Min(_m.Height, _box.Height);
                                double _x = _align.EndsWith("Right") ? _box.Right - _w : _align.EndsWith("Center") ? _box.X + (_box.Width - _w) / 2 : _box.X;
                                double _y = _align.StartsWith("Bottom") ? _box.Bottom - _h : _align.StartsWith("Middle") ? _box.Y + (_box.Height - _h) / 2 : _box.Y;
                                _box = new Rect(_x, _y, _w, _h);
                            }
                        }
                    }
                    _boxes.Add(new KeyValuePair<string, Rect>(_t.GetAttribute("Name"), _box));
                }
            }
            Field _sel = m_Fields.SelectedItem as Field;
            int _overlaps = 0;
            foreach (KeyValuePair<string, Rect> _b in _boxes)
            {
                // measured text is ~10% wider than what the renderer draws: only count real overlaps
                bool _overlap = _boxes.Any(o => o.Key != _b.Key && IsRealOverlap(o.Value, _b.Value));
                if (_overlap) _overlaps++;
                bool _isSel = _sel != null && _sel.Name == _b.Key;
                Brush _stroke = _isSel ? Brushes.Yellow : _overlap ? Brushes.Red : _overflow.Contains(_b.Key) ? Brushes.Orange : new SolidColorBrush(Color.FromArgb(140, 80, 160, 255));
                Rectangle _r = new Rectangle
                {
                    Width = _b.Value.Width,
                    Height = _b.Value.Height,
                    Stroke = _stroke,
                    StrokeThickness = _isSel || _overlap ? 4 : 2,
                    Fill = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)),  // clickable
                    ToolTip = _b.Key,
                    Cursor = System.Windows.Input.Cursors.Hand
                };
                string _name = _b.Key;
                _r.MouseLeftButtonDown += delegate { m_Fields.SelectedItem = m_List.FirstOrDefault(x => x.Name == _name); };
                Canvas.SetLeft(_r, _b.Value.X);
                Canvas.SetTop(_r, _b.Value.Y);
                m_Overlay.Children.Add(_r);
            }
            List<string> _pairs = new List<string>();
            for (int i = 0; i < _boxes.Count; i++)
            {
                for (int j = i + 1; j < _boxes.Count; j++)
                {
                    if (IsRealOverlap(_boxes[i].Value, _boxes[j].Value))
                    {
                        _pairs.Add(_boxes[i].Key + " / " + _boxes[j].Key);
                    }
                }
            }
            m_Status.Text = string.Format("{0} text fields. {1} overlapping (red), {2} too long for their box (orange){3}.",
                _boxes.Count, _overlaps, _overflow.Count,
                FileManager.Configuration.Options.ShrinkSheetTextToFit ? "; long text is shrunk to fit" : string.Empty)
                + (_pairs.Count != 0 ? Environment.NewLine + "Overlapping: " + string.Join(";  ", _pairs.ToArray()) : string.Empty)
                + (_overflow.Count != 0 ? Environment.NewLine + "Too long: " + string.Join(", ", _overflow.ToArray()) : string.Empty);
        }
    }
}

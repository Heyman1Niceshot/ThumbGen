using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml;

namespace ThumbGen
{
    /// <summary>Per-template change to one text element (saved in SheetAdjustments\&lt;template&gt;.xml).</summary>
    public class TextAdjustment
    {
        public string Name;
        public double? FontSize;      // absolute size; null = template's size
        public int DX, DY;            // move
        public int DWidth, DHeight;   // grow / shrink the box
        public bool? Shrink;          // null = follow the global option

        public bool IsEmpty
        {
            get { return FontSize == null && DX == 0 && DY == 0 && DWidth == 0 && DHeight == 0 && Shrink == null; }
        }
    }

    /// <summary>
    /// Makes sheet text fit: applies the user's per-template adjustments (font size, position, box size)
    /// and optionally shrinks any text that would overflow its box, by measuring it with the same font.
    /// Works on the template XML right before ThumbGen.Renderer draws it; the original template files are
    /// never modified.
    /// </summary>
    public static class SheetTextFitter
    {
        public const int InnerPadding = 6;
        public const double MinShrinkFactor = 0.6;   // smaller becomes hard to read

        public static string AdjustmentsFolder
        {
            get
            {
                Assembly _entry = Assembly.GetEntryAssembly();
                string _dir = _entry != null ? Path.GetDirectoryName(_entry.Location) : AppDomain.CurrentDomain.BaseDirectory;
                return Path.Combine(_dir, "SheetAdjustments");
            }
        }

        private static string FileFor(string templateName)
        {
            string _safe = string.Join("_", (templateName ?? "default").Split(Path.GetInvalidFileNameChars()));
            return Path.Combine(AdjustmentsFolder, _safe + ".xml");
        }

        private static double? s_FixedBoxScale;

        /// <summary>
        /// How much bigger ThumbGen.Renderer draws text in fixed-size boxes than its point size at 96 DPI.
        /// On a 125% display it is about 1.25 (the renderer follows the screen DPI). Measured once by
        /// rendering a test string and finding its pixels, so it is right on every machine.
        /// </summary>
        public static double FixedBoxScale
        {
            get
            {
                if (s_FixedBoxScale == null)
                {
                    s_FixedBoxScale = Calibrate();
                    Loggy.Logger.Debug("Sheet text scale factor: {0:0.000}", s_FixedBoxScale.Value);
                }
                return s_FixedBoxScale.Value;
            }
        }

        private static double Calibrate()
        {
            const string _text = "MMMMMMMMMM";
            try
            {
                string _xml = "<ImageDrawTemplate><OutputImageSettings ColorDepth=\"Format32bppAlpha\" ImageFormat=\"Png\" JpegCompressionLevel=\"80\" Dpi=\"96\" />" +
                    "<Canvas AutoSize=\"False\" CenterElements=\"False\" Height=\"200\" Width=\"1900\" Fill=\"Solid,-16777216,-16777216,BackwardDiagonal,-1,-16777216,0,,Tile,None,50,100,,,,0,0,0,0,Line,True\" />" +
                    "<Elements><TextElement Name=\"cal\" X=\"0\" Y=\"0\" Width=\"1880\" Height=\"190\" AutoSize=\"False\" Multiline=\"False\" Font=\"Arial,40,Point,,0\" ForeColor=\"-1\" StrokeColor=\"-16777216\" StrokeWidth=\"0\" Text=\"" + _text + "\" TextAlignment=\"TopLeft\" TextQuality=\"AntiAlias\" /></Elements></ImageDrawTemplate>";
                ThumbGen.Renderer.RenderedResult _r = new ThumbGen.Renderer.TemplateRenderer().Render(_xml, System.Drawing.Imaging.ImageFormat.Png);
                int _left = int.MaxValue, _right = -1;
                using (MemoryStream _ms = new MemoryStream(_r.Data))
                using (Bitmap _img = new Bitmap(_ms))
                {
                    for (int x = 0; x < _img.Width; x++)
                    {
                        for (int y = 0; y < _img.Height; y += 2)
                        {
                            Color _c = _img.GetPixel(x, y);
                            if (_c.R > 128 && _c.G > 128 && _c.B > 128)
                            {
                                _left = Math.Min(_left, x);
                                _right = Math.Max(_right, x);
                                break;
                            }
                        }
                    }
                }
                if (_right <= _left)
                {
                    return 1.0;
                }
                using (Bitmap _bmp = NewMeasureBitmap())
                using (Graphics _g = Graphics.FromImage(_bmp))
                using (Font _f = new Font("Arial", 40, FontStyle.Regular, GraphicsUnit.Point))
                {
                    _g.PageUnit = GraphicsUnit.Pixel;
                    _g.TextRenderingHint = TextRenderingHint.AntiAlias;
                    double _measured = _g.MeasureString(_text, _f, int.MaxValue, StringFormat.GenericTypographic).Width;
                    double _scale = (_right - _left + 1) / _measured;
                    // sanity: between 1x and 3x, else assume none
                    return _scale > 0.9 && _scale < 3.0 ? Math.Max(1.0, _scale) : 1.0;
                }
            }
            catch (Exception ex)
            {
                Loggy.Logger.DebugException("text scale calibration", ex);
                return 1.0;
            }
        }

        /// <summary>Measuring surface at 96 DPI (the templates' DPI), whatever the screen scaling is.</summary>
        public static Bitmap NewMeasureBitmap()
        {
            Bitmap _b = new Bitmap(1, 1);
            _b.SetResolution(96, 96);
            return _b;
        }

        public static Dictionary<string, TextAdjustment> Load(string templateName)
        {
            Dictionary<string, TextAdjustment> _r = new Dictionary<string, TextAdjustment>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string _f = FileFor(templateName);
                if (!File.Exists(_f))
                {
                    return _r;
                }
                XmlDocument _d = new XmlDocument();
                _d.Load(_f);
                foreach (XmlElement _e in _d.SelectNodes("/SheetAdjustments/Text"))
                {
                    TextAdjustment _a = new TextAdjustment { Name = _e.GetAttribute("Name") };
                    double _fs;
                    if (double.TryParse(_e.GetAttribute("FontSize"), NumberStyles.Float, CultureInfo.InvariantCulture, out _fs) && _fs > 0)
                    {
                        _a.FontSize = _fs;
                    }
                    int.TryParse(_e.GetAttribute("DX"), out _a.DX);
                    int.TryParse(_e.GetAttribute("DY"), out _a.DY);
                    int.TryParse(_e.GetAttribute("DWidth"), out _a.DWidth);
                    int.TryParse(_e.GetAttribute("DHeight"), out _a.DHeight);
                    string _s = _e.GetAttribute("Shrink");
                    _a.Shrink = _s == "On" ? true : _s == "Off" ? (bool?)false : null;
                    if (!string.IsNullOrEmpty(_a.Name))
                    {
                        _r[_a.Name] = _a;
                    }
                }
            }
            catch (Exception ex)
            {
                Loggy.Logger.DebugException("Cannot read sheet adjustments", ex);
            }
            return _r;
        }

        public static void Save(string templateName, IEnumerable<TextAdjustment> adjustments)
        {
            Directory.CreateDirectory(AdjustmentsFolder);
            XmlDocument _d = new XmlDocument();
            XmlElement _root = _d.CreateElement("SheetAdjustments");
            _root.SetAttribute("Template", templateName ?? string.Empty);
            _d.AppendChild(_root);
            foreach (TextAdjustment _a in adjustments.Where(x => x != null && !x.IsEmpty))
            {
                XmlElement _e = _d.CreateElement("Text");
                _e.SetAttribute("Name", _a.Name);
                if (_a.FontSize.HasValue) _e.SetAttribute("FontSize", _a.FontSize.Value.ToString("0.#", CultureInfo.InvariantCulture));
                if (_a.DX != 0) _e.SetAttribute("DX", _a.DX.ToString(CultureInfo.InvariantCulture));
                if (_a.DY != 0) _e.SetAttribute("DY", _a.DY.ToString(CultureInfo.InvariantCulture));
                if (_a.DWidth != 0) _e.SetAttribute("DWidth", _a.DWidth.ToString(CultureInfo.InvariantCulture));
                if (_a.DHeight != 0) _e.SetAttribute("DHeight", _a.DHeight.ToString(CultureInfo.InvariantCulture));
                if (_a.Shrink.HasValue) _e.SetAttribute("Shrink", _a.Shrink.Value ? "On" : "Off");
                _root.AppendChild(_e);
            }
            string _f = FileFor(templateName);
            if (!_root.HasChildNodes)
            {
                if (File.Exists(_f))
                {
                    File.Delete(_f);
                }
                return;
            }
            _d.Save(_f);
        }

        // Font="Arial,55,Point,,0"  -> family, size, unit, style, charset
        public static bool TryParseFont(string font, out string family, out double size, out FontStyle style)
        {
            family = null; size = 0; style = FontStyle.Regular;
            if (string.IsNullOrEmpty(font))
            {
                return false;
            }
            string[] _p = font.Split(',');
            if (_p.Length < 2 || !double.TryParse(_p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out size))
            {
                return false;
            }
            family = _p[0];
            if (_p.Length > 3 && !string.IsNullOrEmpty(_p[3]))
            {
                foreach (string _s in _p[3].Split(new[] { ' ', '|' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    FontStyle _fs;
                    if (Enum.TryParse(_s.Trim(), true, out _fs))
                    {
                        style |= _fs;
                    }
                }
            }
            return true;
        }

        public static string WithFontSize(string font, double size)
        {
            string[] _p = font.Split(',');
            _p[1] = size.ToString("0.#", CultureInfo.InvariantCulture);
            return string.Join(",", _p);
        }

        private static int Int(XmlElement e, string attr)
        {
            int _v;
            return int.TryParse(e.GetAttribute(attr), out _v) ? _v : 0;
        }

        /// <summary>Does the text fit in width x height with the given font? (single line or wrapped)</summary>
        public static bool Fits(Graphics g, string text, string family, double size, FontStyle style, int width, int height, bool multiline)
        {
            // the renderer keeps some inner padding in fixed-size boxes (it starts cutting text with "..."
            // about 6 px before the box edge), so measure against the usable width
            int _usable = Math.Max(1, width - 2 * InnerPadding);
            // measure at the size the renderer will really draw (see FixedBoxScale)
            using (Font _f = new Font(family, (float)(size * FixedBoxScale), style, GraphicsUnit.Point))
            {
                SizeF _s = multiline ? g.MeasureString(text, _f, _usable) : g.MeasureString(text, _f);
                return _s.Width <= _usable + 1 && _s.Height <= height + 1;
            }
        }

        /// <summary>Applies the adjustments of templateName and (if enabled) shrink-to-fit to a template XML.</summary>
        public static string Apply(string templateXml, string templateName, bool shrinkEnabled)
        {
            if (string.IsNullOrEmpty(templateXml))
            {
                return templateXml;
            }
            Dictionary<string, TextAdjustment> _adj = Load(templateName);
            if (_adj.Count == 0 && !shrinkEnabled)
            {
                return templateXml;
            }
            try
            {
                XmlDocument _doc = new XmlDocument();
                _doc.LoadXml(templateXml);
                XmlNodeList _texts = _doc.SelectNodes("//TextElement");
                if (_texts == null || _texts.Count == 0)
                {
                    return templateXml;
                }
                using (Bitmap _bmp = NewMeasureBitmap())
                using (Graphics _g = Graphics.FromImage(_bmp))
                {
                    _g.TextRenderingHint = TextRenderingHint.AntiAlias;
                    _g.PageUnit = System.Drawing.GraphicsUnit.Pixel;
                    foreach (XmlElement _t in _texts)
                    {
                        TextAdjustment _a;
                        _adj.TryGetValue(_t.GetAttribute("Name"), out _a);
                        if (_a != null)
                        {
                            if (_a.DX != 0) _t.SetAttribute("X", (Int(_t, "X") + _a.DX).ToString(CultureInfo.InvariantCulture));
                            if (_a.DY != 0) _t.SetAttribute("Y", (Int(_t, "Y") + _a.DY).ToString(CultureInfo.InvariantCulture));
                            if (_a.DWidth != 0) _t.SetAttribute("Width", Math.Max(1, Int(_t, "Width") + _a.DWidth).ToString(CultureInfo.InvariantCulture));
                            if (_a.DHeight != 0) _t.SetAttribute("Height", Math.Max(1, Int(_t, "Height") + _a.DHeight).ToString(CultureInfo.InvariantCulture));
                            if (_a.FontSize.HasValue && !string.IsNullOrEmpty(_t.GetAttribute("Font")))
                            {
                                _t.SetAttribute("Font", WithFontSize(_t.GetAttribute("Font"), _a.FontSize.Value));
                            }
                        }

                        bool _shrink = _a != null && _a.Shrink.HasValue ? _a.Shrink.Value : shrinkEnabled;
                        if (!_shrink || string.Equals(_t.GetAttribute("AutoSize"), "True", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }
                        string _text = _t.GetAttribute("Text");
                        if (string.IsNullOrEmpty(_text) || _text.Contains("%"))
                        {
                            continue;   // empty or still a token: nothing to measure
                        }
                        string _family; double _size; FontStyle _style;
                        if (!TryParseFont(_t.GetAttribute("Font"), out _family, out _size, out _style))
                        {
                            continue;
                        }
                        int _w = Int(_t, "Width"), _h = Int(_t, "Height");
                        bool _multi = string.Equals(_t.GetAttribute("Multiline"), "True", StringComparison.OrdinalIgnoreCase);
                        if (_w <= 0 || _h <= 0 || Fits(_g, _text, _family, _size, _style, _w, _h, _multi))
                        {
                            continue;
                        }
                        double _min = Math.Max(6, _size * MinShrinkFactor);
                        double _s = _size;
                        while (_s > _min && !Fits(_g, _text, _family, _s, _style, _w, _h, _multi))
                        {
                            _s = Math.Max(_min, _s - Math.Max(0.5, _s * 0.05));
                        }
                        _t.SetAttribute("Font", WithFontSize(_t.GetAttribute("Font"), Math.Round(_s, 1)));
                    }
                }
                return _doc.OuterXml;
            }
            catch (Exception ex)
            {
                Loggy.Logger.DebugException("SheetTextFitter", ex);
                return templateXml;
            }
        }
    }
}

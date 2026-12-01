using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web;
using Newtonsoft.Json.Linq;

namespace ThumbGen
{
    /// <summary>
    /// Reads what modern movie pages publish for search engines: schema.org JSON-LD (@type Movie / TVSeries)
    /// and OpenGraph / video:* meta tags. Much more stable than scraping page layout.
    /// </summary>
    public static class PageMeta
    {
        /// <summary>All content values of &lt;meta property|name="..." content="..."&gt;, in page order.</summary>
        public static List<string> Meta(string html, string property)
        {
            List<string> _result = new List<string>();
            if (string.IsNullOrEmpty(html))
            {
                return _result;
            }
            string _p = Regex.Escape(property);
            foreach (Match _m in Regex.Matches(html, "<meta\\s[^>]*(?:property|name)=\"" + _p + "\"[^>]*content=\"(?<v>[^\"]*)\"", RegexOptions.IgnoreCase))
            {
                _result.Add(HttpUtility.HtmlDecode(_m.Groups["v"].Value).Trim());
            }
            foreach (Match _m in Regex.Matches(html, "<meta\\s[^>]*content=\"(?<v>[^\"]*)\"[^>]*(?:property|name)=\"" + _p + "\"", RegexOptions.IgnoreCase))
            {
                _result.Add(HttpUtility.HtmlDecode(_m.Groups["v"].Value).Trim());
            }
            return _result;
        }

        public static string FirstMeta(string html, string property)
        {
            return Meta(html, property).FirstOrDefault(x => !string.IsNullOrEmpty(x));
        }

        /// <summary>First JSON-LD object whose @type is one of the given types (searches @graph and arrays).</summary>
        public static JObject FindJsonLd(string html, params string[] types)
        {
            if (string.IsNullOrEmpty(html))
            {
                return null;
            }
            foreach (Match _m in Regex.Matches(html, "<script[^>]+application/ld\\+json[^>]*>(?<j>.*?)</script>", RegexOptions.IgnoreCase | RegexOptions.Singleline))
            {
                JToken _root;
                try
                {
                    // some sites (e.g. Letterboxd) wrap the JSON in /* <![CDATA[ */ ... /* ]]> */
                    string _json = Regex.Replace(_m.Groups["j"].Value, "/\\*\\s*<!\\[CDATA\\[\\s*\\*/|/\\*\\s*\\]\\]>\\s*\\*/", string.Empty);
                    _root = JToken.Parse(_json);
                }
                catch
                {
                    continue;
                }
                JObject _found = Find(_root, types);
                if (_found != null)
                {
                    return _found;
                }
            }
            return null;
        }

        private static JObject Find(JToken token, string[] types)
        {
            if (token is JArray)
            {
                foreach (JToken _t in (JArray)token)
                {
                    JObject _f = Find(_t, types);
                    if (_f != null)
                    {
                        return _f;
                    }
                }
                return null;
            }
            JObject _o = token as JObject;
            if (_o == null)
            {
                return null;
            }
            JToken _type = _o["@type"];
            IEnumerable<string> _typeNames = _type is JArray ? ((JArray)_type).Select(x => x.ToString()) : new[] { _type != null ? _type.ToString() : string.Empty };
            if (_typeNames.Any(x => types.Contains(x, StringComparer.OrdinalIgnoreCase)))
            {
                return _o;
            }
            return _o["@graph"] != null ? Find(_o["@graph"], types) : null;
        }

        private static string Text(JToken t)
        {
            if (t == null || t.Type == JTokenType.Null)
            {
                return null;
            }
            string _s = t.Type == JTokenType.Object ? (string)t["name"] ?? (string)t["url"] : t.ToString();
            return string.IsNullOrEmpty(_s) ? null : HttpUtility.HtmlDecode(HttpUtility.HtmlDecode(_s)).Trim();
        }

        /// <summary>Names from a string, a comma separated string, an object or an array of objects.</summary>
        public static List<string> Names(JToken t)
        {
            List<string> _r = new List<string>();
            if (t == null)
            {
                return _r;
            }
            if (t is JArray)
            {
                _r.AddRange(((JArray)t).Select(Text).Where(x => !string.IsNullOrEmpty(x)));
            }
            else
            {
                string _s = Text(t);
                if (!string.IsNullOrEmpty(_s))
                {
                    _r.AddRange(_s.Split(',').Select(x => x.Trim()).Where(x => x.Length != 0));
                }
            }
            return _r.Distinct().ToList();
        }

        /// <summary>Fills a MovieInfo from a schema.org Movie/TVSeries object; returns the image URL (or null).</summary>
        public static string FillMovieInfo(JObject movie, MovieInfo info)
        {
            if (movie == null || info == null)
            {
                return null;
            }
            info.Name = Text(movie["name"]) ?? info.Name;
            string _alt = Text(movie["alternateName"]);
            info.OriginalTitle = !string.IsNullOrEmpty(_alt) ? _alt : (info.OriginalTitle ?? info.Name);
            string _plot = Text(movie["description"]);
            if (!string.IsNullOrEmpty(_plot))
            {
                info.Overview = Regex.Replace(_plot, "<[^>]+>", string.Empty).Trim();
            }
            string _date = Text(movie["datePublished"]) ?? Text(movie["dateCreated"]) ?? Text(movie.SelectToken("releasedEvent.startDate"));
            if (!string.IsNullOrEmpty(_date) && Regex.IsMatch(_date, "^\\d{4}"))
            {
                info.Year = info.Year ?? _date.Substring(0, 4);
                DateTime _d;
                if (DateTime.TryParse(_date, CultureInfo.InvariantCulture, DateTimeStyles.None, out _d))
                {
                    try
                    {
                        info.SetReleaseDate(_d.ToString(FileManager.Configuration.Options.CustomDateFormat));
                    }
                    catch { }
                }
            }
            info.Genre.AddRange(Names(movie["genre"]).Where(x => !info.Genre.Contains(x)));
            info.Director.AddRange(Names(movie["director"]).Where(x => !info.Director.Contains(x)));
            info.Cast.AddRange(Names(movie["actor"]).Where(x => !info.Cast.Contains(x)));
            info.Countries.AddRange(Names(movie["countryOfOrigin"]).Where(x => !info.Countries.Contains(x)));

            // ISO 8601 duration, e.g. PT136M or PT2H16M
            string _duration = Text(movie["duration"]);
            if (!string.IsNullOrEmpty(_duration))
            {
                Match _dm = Regex.Match(_duration, "PT(?:(?<h>\\d+)H)?(?:(?<m>\\d+)M)?", RegexOptions.IgnoreCase);
                if (_dm.Success && (_dm.Groups["h"].Success || _dm.Groups["m"].Success))
                {
                    int _min = (_dm.Groups["h"].Success ? int.Parse(_dm.Groups["h"].Value) * 60 : 0) + (_dm.Groups["m"].Success ? int.Parse(_dm.Groups["m"].Value) : 0);
                    info.Runtime = _min.ToString(CultureInfo.InvariantCulture);
                }
            }

            // rating normalized to 0-10
            JToken _rating = movie["aggregateRating"];
            if (_rating != null)
            {
                double _v, _best;
                if (double.TryParse(Text(_rating["ratingValue"]), NumberStyles.Float, CultureInfo.InvariantCulture, out _v) && _v > 0)
                {
                    if (!double.TryParse(Text(_rating["bestRating"]), NumberStyles.Float, CultureInfo.InvariantCulture, out _best) || _best <= 0)
                    {
                        _best = 10;
                    }
                    info.Rating = (_v * 10.0 / _best).ToString("0.#", CultureInfo.InvariantCulture);
                }
            }

            JToken _image = movie["image"];
            if (_image is JArray)
            {
                _image = ((JArray)_image).FirstOrDefault();
            }
            return Text(_image);
        }

        public static string AbsoluteUrl(string baseUrl, string url)
        {
            if (string.IsNullOrEmpty(url))
            {
                return url;
            }
            Uri _abs;
            return Uri.TryCreate(new Uri(baseUrl), HttpUtility.HtmlDecode(url), out _abs) ? _abs.AbsoluteUri : url;
        }
    }
}

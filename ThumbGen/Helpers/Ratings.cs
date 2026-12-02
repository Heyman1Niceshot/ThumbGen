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
    /// Extra ratings for movie sheets (Rotten Tomatoes critics/audience, Letterboxd, Trakt) and the
    /// "Rating shown on movie sheets" setting (Original / Rotten Tomatoes / Both).
    /// Keyless sources: rottentomatoes.com and letterboxd.com pages. With the user's keys: MDBList, Trakt.
    /// </summary>
    public static class Ratings
    {
        public const string ModeOriginal = "Original";
        public const string ModeRottenTomatoes = "RottenTomatoes";
        public const string ModeBoth = "Both";

        public static string Mode
        {
            get
            {
                string _m = FileManager.Configuration != null ? FileManager.Configuration.Options.RatingShown : null;
                return string.IsNullOrEmpty(_m) ? ModeOriginal : _m;
            }
        }

        private static string Pct(string s)
        {
            int _v;
            return int.TryParse(s, out _v) ? _v.ToString(CultureInfo.InvariantCulture) : null;
        }

        /// <summary>Reads Tomatometer and Popcornmeter (0-100) from a Rotten Tomatoes movie page.</summary>
        public static void ReadRottenTomatoesScores(string page, MovieInfo info)
        {
            if (string.IsNullOrEmpty(page) || info == null)
            {
                return;
            }
            Match _c = Regex.Match(page, "=\"criticsScore\"[^>]*>\\s*(\\d+)%\\s*<", RegexOptions.IgnoreCase);
            Match _a = Regex.Match(page, "=\"audienceScore\"[^>]*>\\s*(\\d+)%\\s*<", RegexOptions.IgnoreCase);
            if (_c.Success)
            {
                info.RottenTomatoesCritics = Pct(_c.Groups[1].Value);
            }
            if (_a.Success)
            {
                info.RottenTomatoesAudience = Pct(_a.Groups[1].Value);
            }
        }

        /// <summary>Finds the Rotten Tomatoes page for title/year; returns its URL or null.</summary>
        public static string FindRottenTomatoesUrl(string title, string year)
        {
            if (string.IsNullOrEmpty(title))
            {
                return null;
            }
            string _page = Helpers.GetPage("https://www.rottentomatoes.com/search?search=" + Uri.EscapeDataString(title));
            if (string.IsNullOrEmpty(_page))
            {
                return null;
            }
            // <search-page-media-row ... release-year="1999" ...> ... <a href="https://www.rottentomatoes.com/m/matrix" ... data-qa="info-name"
            string _first = null;
            foreach (Match _m in Regex.Matches(_page, "<search-page-media-row[^>]*release-year=\"(?<y>\\d*)\"[^>]*>.*?<a href=\"(?<u>https://www\\.rottentomatoes\\.com/m/[^\"/]+)\"[^>]*data-qa=\"info-name\"",
                RegexOptions.IgnoreCase | RegexOptions.Singleline))
            {
                string _y = _m.Groups["y"].Value;
                if (string.IsNullOrEmpty(year) || _y == year)
                {
                    return _m.Groups["u"].Value;
                }
                if (_first == null)
                {
                    int _yi, _wanted;
                    // allow a 1 year difference (release dates differ by country)
                    if (int.TryParse(_y, out _yi) && int.TryParse(year, out _wanted) && Math.Abs(_yi - _wanted) <= 1)
                    {
                        _first = _m.Groups["u"].Value;
                    }
                }
            }
            return _first;
        }

        private static readonly Dictionary<string, bool> s_Done = new Dictionary<string, bool>();

        /// <summary>
        /// Fills the extra rating fields that are still empty. Only goes online when the sheet needs them
        /// (mode is not Original, or the template uses one of the extra rating tokens).
        /// </summary>
        public static void Enrich(MovieInfo info, bool templateUsesExtraTokens)
        {
            if (info == null || (Mode == ModeOriginal && !templateUsesExtraTokens))
            {
                return;
            }
            string _key = (info.IMDBID ?? string.Empty) + "|" + info.Name + "|" + info.Year;
            lock (s_Done)
            {
                if (s_Done.ContainsKey(_key))
                {
                    return;
                }
                s_Done[_key] = true;
            }
            try
            {
                // 1. MDBList (user's key): all of them at once
                if (ApiKeys.Has(ApiKeys.MdbList) && !string.IsNullOrEmpty(info.IMDBID))
                {
                    string _json = Helpers.GetPage(string.Format("https://api.mdblist.com/imdb/movie/{0}?apikey={1}", HttpUtility.UrlEncode(info.IMDBID), ApiKeys.Get(ApiKeys.MdbList)));
                    JToken _m = string.IsNullOrEmpty(_json) ? null : JToken.Parse(_json);
                    JArray _ratings = _m != null ? _m.SelectToken("ratings") as JArray : null;
                    if (_ratings != null)
                    {
                        foreach (JToken _r in _ratings)
                        {
                            string _src = ((string)_r["source"] ?? string.Empty).ToLowerInvariant();
                            string _val = _r["value"] != null && _r["value"].Type != JTokenType.Null ? _r["value"].ToString() : null;
                            if (string.IsNullOrEmpty(_val))
                            {
                                continue;
                            }
                            if (_src == "tomatoes" && string.IsNullOrEmpty(info.RottenTomatoesCritics)) info.RottenTomatoesCritics = Pct(_val);
                            if ((_src == "popcorn" || _src == "tomatoesaudience") && string.IsNullOrEmpty(info.RottenTomatoesAudience)) info.RottenTomatoesAudience = Pct(_val);
                            if (_src == "letterboxd" && string.IsNullOrEmpty(info.LetterboxdRating)) info.LetterboxdRating = _val;
                            if (_src == "trakt" && string.IsNullOrEmpty(info.TraktRating)) info.TraktRating = Pct(_val);
                            if (_src == "metacritic" && string.IsNullOrEmpty(info.Metascore)) info.Metascore = _val;
                        }
                    }
                }

                // 2. Rotten Tomatoes page (no key)
                if (string.IsNullOrEmpty(info.RottenTomatoesCritics) || string.IsNullOrEmpty(info.RottenTomatoesAudience))
                {
                    string _url = FindRottenTomatoesUrl(info.Name, info.Year);
                    if (!string.IsNullOrEmpty(_url))
                    {
                        MovieInfo _tmp = new MovieInfo();
                        ReadRottenTomatoesScores(Helpers.GetPage(_url), _tmp);
                        info.RottenTomatoesCritics = info.RottenTomatoesCritics ?? _tmp.RottenTomatoesCritics;
                        info.RottenTomatoesAudience = info.RottenTomatoesAudience ?? _tmp.RottenTomatoesAudience;
                    }
                }

                // 3. Letterboxd page by IMDb id (no key)
                if (string.IsNullOrEmpty(info.LetterboxdRating) && !string.IsNullOrEmpty(info.IMDBID))
                {
                    JObject _ld = PageMeta.FindJsonLd(Helpers.GetPage("https://letterboxd.com/imdb/" + info.IMDBID + "/"), "Movie");
                    if (_ld != null && _ld["aggregateRating"] != null && _ld["aggregateRating"]["ratingValue"] != null)
                    {
                        double _v;
                        if (double.TryParse(_ld["aggregateRating"]["ratingValue"].ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out _v))
                        {
                            info.LetterboxdRating = _v.ToString("0.0", CultureInfo.InvariantCulture);
                        }
                    }
                }

                // 4. Trakt (user's client id)
                if (string.IsNullOrEmpty(info.TraktRating) && ApiKeys.Has(ApiKeys.Trakt) && !string.IsNullOrEmpty(info.IMDBID))
                {
                    JToken _t = TraktApi.Get("movies/" + info.IMDBID + "/ratings");
                    double _r;
                    if (_t != null && _t["rating"] != null && double.TryParse(_t["rating"].ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out _r) && _r > 0)
                    {
                        info.TraktRating = Math.Round(_r * 10).ToString(CultureInfo.InvariantCulture);
                    }
                }
            }
            catch (Exception ex)
            {
                Loggy.Logger.DebugException("ratings enrich", ex);
            }
        }

        /// <summary>The 0-10 value the sheet's stars / %RATING% should use for the current mode.</summary>
        public static string ShownRating(MovieInfo info)
        {
            if (info == null)
            {
                return null;
            }
            if (Mode == ModeRottenTomatoes && !string.IsNullOrEmpty(info.RottenTomatoesCritics))
            {
                return (int.Parse(info.RottenTomatoesCritics) / 10.0).ToString("0.#", CultureInfo.InvariantCulture);
            }
            return info.Rating;
        }

        /// <summary>Text for %RATING%: "8.7/10", "83%" or "8.7/10 | RT 83%" depending on the mode.</summary>
        public static string RatingText(MovieInfo info)
        {
            if (info == null)
            {
                return string.Empty;
            }
            string _original = string.IsNullOrEmpty(info.Rating) ? null : info.Rating + "/10";
            string _rt = string.IsNullOrEmpty(info.RottenTomatoesCritics) ? null : info.RottenTomatoesCritics + "%";
            switch (Mode)
            {
                case ModeRottenTomatoes:
                    return _rt ?? _original ?? string.Empty;
                case ModeBoth:
                    if (_original != null && _rt != null)
                    {
                        return _original + " | RT " + _rt;
                    }
                    return _original ?? (_rt != null ? "RT " + _rt : string.Empty);
                default:
                    return _original ?? string.Empty;
            }
        }

        public static readonly string[] ExtraTokens = { "%RT_TOMATOMETER%", "%RT_AUDIENCE%", "%LETTERBOXDRATING%", "%TRAKTRATING%", "%IMDBRATING%", "%RATINGSOURCE%" };

        /// <summary>Adds the extra rating tokens to the sheet token table.</summary>
        public static void AddTokens(System.Collections.Hashtable table, MovieInfo info)
        {
            table["%RT_TOMATOMETER%"] = info == null || string.IsNullOrEmpty(info.RottenTomatoesCritics) ? string.Empty : info.RottenTomatoesCritics + "%";
            table["%RT_AUDIENCE%"] = info == null || string.IsNullOrEmpty(info.RottenTomatoesAudience) ? string.Empty : info.RottenTomatoesAudience + "%";
            table["%LETTERBOXDRATING%"] = info == null || string.IsNullOrEmpty(info.LetterboxdRating) ? string.Empty : info.LetterboxdRating + "/5";
            table["%TRAKTRATING%"] = info == null || string.IsNullOrEmpty(info.TraktRating) ? string.Empty : info.TraktRating + "%";
            table["%IMDBRATING%"] = info == null || string.IsNullOrEmpty(info.Rating) ? string.Empty : info.Rating + "/10";
            table["%RATINGSOURCE%"] = Mode == ModeRottenTomatoes && info != null && !string.IsNullOrEmpty(info.RottenTomatoesCritics) ? "Rotten Tomatoes"
                                    : Mode == ModeBoth ? "Both" : "Original";
        }
    }
}

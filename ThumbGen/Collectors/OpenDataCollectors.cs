using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Web;
using Newtonsoft.Json.Linq;

namespace ThumbGen
{
    /// <summary>Small JSON helper for the open, keyless services below (custom headers / User-Agent).</summary>
    internal static class OpenJson
    {
        // Wikimedia asks API clients for a descriptive User-Agent
        public const string ToolUserAgent = "ThumbGen/1.4 (+https://github.com/Heyman1Niceshot/ThumbGen)";

        public static JToken Get(string url, string accept, string userAgent)
        {
            try
            {
                using (TimeoutWebClient _c = new TimeoutWebClient())
                {
                    _c.Encoding = System.Text.Encoding.UTF8;
                    _c.Headers[HttpRequestHeader.Accept] = accept ?? "application/json";
                    if (!string.IsNullOrEmpty(userAgent))
                    {
                        _c.Headers[HttpRequestHeader.UserAgent] = userAgent;
                    }
                    return JToken.Parse(_c.DownloadString(url));
                }
            }
            catch (WebException ex)
            {
                if (ex.Response != null)
                {
                    ex.Response.Close();
                }
                Loggy.Logger.DebugException("GET " + url, ex);
                return null;
            }
            catch (Exception ex)
            {
                Loggy.Logger.DebugException("GET " + url, ex);
                return null;
            }
        }

        public static string Str(JToken t, string path)
        {
            JToken _v = t != null ? t.SelectToken(path) : null;
            return _v == null || _v.Type == JTokenType.Null ? null : _v.ToString();
        }
    }

    /// <summary>
    /// Wikipedia (free, no key): fallback plot and poster from the article summary, in the TV shows /
    /// movie sheets language when that Wikipedia exists (else English).
    /// </summary>
    [MovieCollector(BaseCollector.WIKIPEDIA)]
    internal class WikipediaCollector : BaseCollector
    {
        public override Country Country
        {
            get { return Country.International; }
        }

        public override string Host
        {
            get { return "https://en.wikipedia.org"; }
        }

        public override string CollectorName
        {
            get { return WIKIPEDIA; }
        }

        public override bool SupportsMovieInfo
        {
            get { return true; }
        }

        public override string Tooltip
        {
            get { return "Plot summary and poster from Wikipedia (fallback source). Free, no API key."; }
        }

        private static string Lang
        {
            get
            {
                string _l = FileManager.Configuration.Options.MovieSheetsOptions.TVShowsLanguage;
                return string.IsNullOrEmpty(_l) || _l.Length != 2 ? "en" : _l.ToLowerInvariant();
            }
        }

        public override bool GetResults(string keywords, string imdbID, bool skipImages)
        {
            if (string.IsNullOrEmpty(keywords))
            {
                return false;
            }
            foreach (string _lang in new[] { Lang, "en" }.Distinct())
            {
                string _query = keywords + (string.IsNullOrEmpty(this.Year) ? string.Empty : " " + this.Year) + (_lang == "en" ? " film" : string.Empty);
                JToken _search = OpenJson.Get(string.Format("https://{0}.wikipedia.org/w/rest.php/v1/search/page?q={1}&limit=5", _lang, Uri.EscapeDataString(_query)), null, OpenJson.ToolUserAgent);
                JArray _pages = _search != null ? _search.SelectToken("pages") as JArray : null;
                if (_pages == null)
                {
                    continue;
                }
                foreach (JToken _p in _pages.Take(3))
                {
                    string _key = OpenJson.Str(_p, "key");
                    string _desc = OpenJson.Str(_p, "description") ?? string.Empty;
                    // keep articles about films / series (English descriptions say "1999 film ...", "American television series")
                    if (_lang == "en" && !Regex.IsMatch(_desc, "film|series|movie|miniseries|anime", RegexOptions.IgnoreCase))
                    {
                        continue;
                    }
                    JToken _sum = OpenJson.Get(string.Format("https://{0}.wikipedia.org/api/rest_v1/page/summary/{1}", _lang, Uri.EscapeDataString(_key)), null, OpenJson.ToolUserAgent);
                    if (_sum == null)
                    {
                        continue;
                    }
                    MovieInfo _info = new MovieInfo();
                    _info.Name = Regex.Replace(OpenJson.Str(_sum, "title") ?? _key, "\\s*\\((\\d{4} )?(film|movie|TV series)\\)$", string.Empty, RegexOptions.IgnoreCase);
                    _info.OriginalTitle = _info.Name;
                    Match _y = Regex.Match(OpenJson.Str(_sum, "description") ?? _desc, "\\b(19|20)\\d{2}\\b");
                    _info.Year = _y.Success ? _y.Value : null;
                    if (!IsValidYear(_info.Year))
                    {
                        continue;
                    }
                    _info.Overview = OpenJson.Str(_sum, "extract");
                    string _image = OpenJson.Str(_sum, "originalimage.source") ?? OpenJson.Str(_sum, "thumbnail.source");
                    if (!string.IsNullOrEmpty(_image) && _image.Contains("?"))
                    {
                        _image = _image.Substring(0, _image.IndexOf('?'));
                    }
                    ResultMovieItem _item = new ResultMovieItem(_key, _info.Name, _image, CollectorName);
                    _item.MovieInfo = _info;
                    _item.CollectorMovieUrl = OpenJson.Str(_sum, "content_urls.desktop.page");
                    ResultsList.Add(_item);
                }
                if (ResultsList.Count != 0)
                {
                    break;
                }
            }
            return ResultsList.Count != 0;
        }
    }

    /// <summary>Kitsu (free, no key): anime info, poster and cover image (as backdrop).</summary>
    [MovieCollector(BaseCollector.KITSU)]
    internal class KitsuCollector : BaseCollector
    {
        public override Country Country
        {
            get { return Country.International; }
        }

        public override string Host
        {
            get { return "https://kitsu.io"; }
        }

        public override string CollectorName
        {
            get { return KITSU; }
        }

        public override bool SupportsMovieInfo
        {
            get { return true; }
        }

        public override bool SupportsBackdrops
        {
            get { return true; }
        }

        public override string Tooltip
        {
            get { return "Anime movies and series (posters, covers, info). Free, no API key."; }
        }

        public override bool GetResults(string keywords, string imdbID, bool skipImages)
        {
            if (string.IsNullOrEmpty(keywords))
            {
                return false;
            }
            JToken _r = OpenJson.Get("https://kitsu.io/api/edge/anime?page[limit]=6&filter[text]=" + Uri.EscapeDataString(keywords), "application/vnd.api+json", null);
            JArray _data = _r != null ? _r.SelectToken("data") as JArray : null;
            if (_data == null)
            {
                return false;
            }
            foreach (JToken _a in _data)
            {
                JToken _at = _a.SelectToken("attributes");
                MovieInfo _info = new MovieInfo();
                _info.Name = OpenJson.Str(_at, "titles.en") ?? OpenJson.Str(_at, "canonicalTitle");
                _info.OriginalTitle = OpenJson.Str(_at, "titles.ja_jp") ?? OpenJson.Str(_at, "canonicalTitle");
                string _start = OpenJson.Str(_at, "startDate");
                _info.Year = !string.IsNullOrEmpty(_start) && _start.Length >= 4 ? _start.Substring(0, 4) : null;
                if (string.IsNullOrEmpty(_info.Name) || !IsValidYear(_info.Year))
                {
                    continue;
                }
                _info.Overview = OpenJson.Str(_at, "synopsis");
                double _avg;
                if (double.TryParse(OpenJson.Str(_at, "averageRating"), NumberStyles.Float, CultureInfo.InvariantCulture, out _avg) && _avg > 0)
                {
                    _info.Rating = (_avg / 10.0).ToString("0.#", CultureInfo.InvariantCulture);
                }
                _info.Runtime = OpenJson.Str(_at, "episodeLength");
                _info.Certification = OpenJson.Str(_at, "ageRating");
                string _id = OpenJson.Str(_a, "id");
                string _poster = OpenJson.Str(_at, "posterImage.original") ?? OpenJson.Str(_at, "posterImage.large");
                ResultMovieItem _item = new ResultMovieItem(_id, _info.Name, _poster, CollectorName);
                _item.MovieInfo = _info;
                _item.CollectorMovieUrl = "https://kitsu.app/anime/" + OpenJson.Str(_at, "slug");
                ResultsList.Add(_item);
                string _cover = OpenJson.Str(_at, "coverImage.original") ?? OpenJson.Str(_at, "coverImage.large");
                if (!skipImages && !string.IsNullOrEmpty(_cover))
                {
                    BackdropItem _bi = new BackdropItem(_id, null, CollectorName, OpenJson.Str(_at, "coverImage.small") ?? _cover, _cover);
                    _bi.SetSize("1920", "400");
                    BackdropsList.Add(_bi);
                }
            }
            return ResultsList.Count != 0;
        }
    }

    /// <summary>
    /// IMDb data through Cinemeta (free, no key): IMDb title search, IMDb rating and info, plus poster,
    /// background and logo images (metahub).
    /// </summary>
    [MovieCollector(BaseCollector.CINEMETA)]
    internal class CinemetaCollector : BaseCollector
    {
        private const int MaxResults = 5;

        public override Country Country
        {
            get { return Country.International; }
        }

        public override string Host
        {
            get { return "https://v3-cinemeta.strem.io"; }
        }

        public override string CollectorName
        {
            get { return CINEMETA; }
        }

        public override bool SupportsMovieInfo
        {
            get { return true; }
        }

        public override bool SupportsBackdrops
        {
            get { return true; }
        }

        public override bool SupportsIMDbSearch
        {
            get { return true; }
        }

        public override string Tooltip
        {
            get { return "IMDb info and rating with poster, background and logo. Free, no API key."; }
        }

        public override bool GetResults(string keywords, string imdbID, bool skipImages)
        {
            List<string> _ids = new List<string>();
            if (!string.IsNullOrEmpty(imdbID))
            {
                _ids.Add(imdbID);
            }
            else
            {
                _ids.AddRange(ImdbData.Search(keywords, this.Year, MaxResults).Select(x => x.IMDBID));
            }
            foreach (string _id in _ids.Distinct().Take(MaxResults))
            {
                if (FileManager.CancellationPending)
                {
                    break;
                }
                JToken _m = ImdbData.GetMeta(_id);
                if (_m == null)
                {
                    continue;
                }
                MovieInfo _info = new MovieInfo();
                _info.IMDBID = _id;
                _info.Name = OpenJson.Str(_m, "name");
                _info.OriginalTitle = _info.Name;
                string _y = OpenJson.Str(_m, "releaseInfo") ?? OpenJson.Str(_m, "year");
                _info.Year = !string.IsNullOrEmpty(_y) && _y.Length >= 4 ? _y.Substring(0, 4) : null;
                if (string.IsNullOrEmpty(_info.Name) || !IsValidYear(_info.Year))
                {
                    continue;
                }
                _info.Overview = OpenJson.Str(_m, "description");
                _info.Rating = ImdbData.GetRating(_id);
                Match _rt = Regex.Match(OpenJson.Str(_m, "runtime") ?? string.Empty, "\\d+");
                _info.Runtime = _rt.Success ? _rt.Value : null;
                foreach (var _pair in new[] { new { L = _info.Genre, P = "genre" }, new { L = _info.Director, P = "director" }, new { L = _info.Writers, P = "writer" }, new { L = _info.Cast, P = "cast" } })
                {
                    JArray _a = _m.SelectToken(_pair.P) as JArray;
                    if (_a != null)
                    {
                        _pair.L.AddRange(_a.Select(x => x.ToString()).Where(x => x.Length != 0));
                    }
                }
                string _type = OpenJson.Str(_m, "type") ?? "movie";
                ResultMovieItem _item = new ResultMovieItem(_id, _info.Name, string.Format("https://images.metahub.space/poster/large/{0}/img", _id), CollectorName);
                _item.MovieInfo = _info;
                _item.CollectorMovieUrl = "https://www.imdb.com/title/" + _id + "/";
                ResultsList.Add(_item);
                if (!skipImages)
                {
                    // full size "large" background (metahub serves it as WebP: the tile shows it through
                    // Windows' WebP codec and ThumbGen converts it to JPEG when it is used, see ImageConvert).
                    // The tile shows the original itself, so its real size can be filled in once loaded.
                    string _bg = string.Format("https://images.metahub.space/background/large/{0}/img", _id);
                    BackdropItem _bi = new BackdropItem(_id, _id, CollectorName, _bg, _bg);
                    BackdropsList.Add(_bi);
                }
            }
            return ResultsList.Count != 0;
        }
    }
}

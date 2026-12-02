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
    /// IMDb data without scraping imdb.com (which now answers apps with a bot challenge, HTTP 202).
    /// Uses Cinemeta (free public IMDb-based metadata service: title, year, plot, cast, director,
    /// writers, runtime, IMDb rating, release date, trailer, IMDb search) and TMDb for the
    /// certification. OMDb (if the user entered a key) adds Metascore/MPAA/tagline-like extras.
    /// </summary>
    public static class ImdbData
    {
        private const string Cinemeta = "https://v3-cinemeta.strem.io";

        private static readonly Dictionary<string, JToken> s_Cache = new Dictionary<string, JToken>(StringComparer.OrdinalIgnoreCase);

        private static JToken GetJson(string url)
        {
            lock (s_Cache)
            {
                JToken _cached;
                if (s_Cache.TryGetValue(url, out _cached))
                {
                    return _cached;
                }
            }
            string _s = Helpers.GetPage(url);
            JToken _t = null;
            if (!string.IsNullOrEmpty(_s))
            {
                try
                {
                    _t = JToken.Parse(_s);
                }
                catch (Exception ex)
                {
                    Loggy.Logger.DebugException("bad JSON from " + url, ex);
                }
            }
            lock (s_Cache)
            {
                s_Cache[url] = _t;
            }
            return _t;
        }

        private static string Str(JToken t, string path)
        {
            JToken _v = t != null ? t.SelectToken(path) : null;
            return _v == null || _v.Type == JTokenType.Null ? null : _v.ToString();
        }

        private static List<string> List(JToken t, string path)
        {
            JArray _a = t != null ? t.SelectToken(path) as JArray : null;
            return _a == null ? new List<string>() : _a.Select(x => x.ToString().Trim()).Where(x => x.Length != 0).Distinct().ToList();
        }

        /// <summary>Cinemeta "meta" object for an IMDb id (movie first, then series), or null.</summary>
        public static JToken GetMeta(string imdbId)
        {
            if (string.IsNullOrEmpty(imdbId))
            {
                return null;
            }
            foreach (string _type in new[] { "movie", "series" })
            {
                JToken _r = GetJson(string.Format("{0}/meta/{1}/{2}.json", Cinemeta, _type, HttpUtility.UrlEncode(imdbId)));
                JToken _m = _r != null ? _r.SelectToken("meta") : null;
                if (_m != null && _m.HasValues && !string.IsNullOrEmpty(Str(_m, "name")))
                {
                    return _m;
                }
            }
            return null;
        }

        /// <summary>IMDb rating (e.g. "8.7"), or null.</summary>
        public static string GetRating(string imdbId)
        {
            string _r = Str(GetMeta(imdbId), "imdbRating");
            double _d;
            if (double.TryParse(_r, NumberStyles.Float, CultureInfo.InvariantCulture, out _d) && _d > 0)
            {
                return _d.ToString("0.0", CultureInfo.InvariantCulture);
            }
            // fallback: OMDb, when the user entered a key
            if (ApiKeys.Has(ApiKeys.Omdb))
            {
                JToken _o = GetJson(string.Format("https://www.omdbapi.com/?i={0}&apikey={1}", HttpUtility.UrlEncode(imdbId), ApiKeys.Get(ApiKeys.Omdb)));
                string _or = Str(_o, "imdbRating");
                if (!string.IsNullOrEmpty(_or) && _or != "N/A")
                {
                    return _or;
                }
            }
            return null;
        }

        /// <summary>Full movie info for an IMDb id (what the old imdb.com scraper used to return).</summary>
        public static MovieInfo GetMovieInfo(string imdbId, string countryCode)
        {
            MovieInfo _result = new MovieInfo();
            JToken _m = GetMeta(imdbId);
            if (_m == null)
            {
                return _result;
            }
            _result.IMDBID = imdbId;
            _result.Name = Str(_m, "name");
            _result.OriginalTitle = _result.Name;
            string _year = Str(_m, "releaseInfo") ?? Str(_m, "year");
            _result.Year = !string.IsNullOrEmpty(_year) && _year.Length >= 4 ? _year.Substring(0, 4) : null;
            _result.Overview = Str(_m, "description");
            _result.Rating = GetRating(imdbId);
            string _runtime = Str(_m, "runtime");
            if (!string.IsNullOrEmpty(_runtime))
            {
                Match _rm = Regex.Match(_runtime, "\\d+");
                _result.Runtime = _rm.Success ? _rm.Value : _runtime;
            }
            _result.Genre = List(_m, "genre");
            if (_result.Genre.Count == 0)
            {
                _result.Genre = List(_m, "genres");
            }
            _result.Director = List(_m, "director");
            _result.Writers = List(_m, "writer");
            _result.Cast = List(_m, "cast");
            string _country = Str(_m, "country");
            if (!string.IsNullOrEmpty(_country))
            {
                _result.Countries = _country.Split(',').Select(x => x.Trim()).Where(x => x.Length != 0).ToList();
            }
            DateTime _released;
            if (DateTime.TryParse(Str(_m, "released"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out _released))
            {
                _result.ReleaseDate = Helpers.GetFormattedDate(_released);
            }
            JArray _trailers = _m.SelectToken("trailers") as JArray;
            if (_trailers != null && _trailers.Count != 0)
            {
                _result.Trailer = "https://www.youtube.com/watch?v=" + Str(_trailers[0], "source");
            }
            _result.Certification = GetCertification(imdbId, countryCode);
            _result.MPAA = _result.Certification;

            // OMDb extras (only with the user's key): Metascore, tagline-less plot fallback, studio
            if (ApiKeys.Has(ApiKeys.Omdb))
            {
                JToken _o = GetJson(string.Format("https://www.omdbapi.com/?i={0}&plot=full&apikey={1}", HttpUtility.UrlEncode(imdbId), ApiKeys.Get(ApiKeys.Omdb)));
                string _ms = Str(_o, "Metascore");
                if (!string.IsNullOrEmpty(_ms) && _ms != "N/A")
                {
                    _result.Metascore = _ms;
                }
                string _prod = Str(_o, "Production");
                if (!string.IsNullOrEmpty(_prod) && _prod != "N/A")
                {
                    _result.Studios.Add(_prod);
                }
                if (string.IsNullOrEmpty(_result.Overview))
                {
                    _result.Overview = Str(_o, "Plot");
                }
            }
            return _result;
        }

        /// <summary>Certification (e.g. "R", "PG-13", "16") for the given country through TMDb.</summary>
        public static string GetCertification(string imdbId, string countryCode)
        {
            try
            {
                string _country = string.IsNullOrEmpty(countryCode) ? "US" : countryCode.ToUpperInvariant();
                JToken _find = GetJson(string.Format("https://api.themoviedb.org/3/find/{0}?api_key={1}&external_source=imdb_id", HttpUtility.UrlEncode(imdbId), TheMovieDbCollector.AccessKey));
                string _tmdb = Str(_find, "movie_results[0].id");
                if (string.IsNullOrEmpty(_tmdb))
                {
                    return null;
                }
                JToken _rd = GetJson(string.Format("https://api.themoviedb.org/3/movie/{0}/release_dates?api_key={1}", _tmdb, TheMovieDbCollector.AccessKey));
                JArray _results = _rd != null ? _rd.SelectToken("results") as JArray : null;
                if (_results == null)
                {
                    return null;
                }
                foreach (string _c in new[] { _country, "US" })
                {
                    JToken _entry = _results.FirstOrDefault(x => Str(x, "iso_3166_1") == _c);
                    JArray _dates = _entry != null ? _entry.SelectToken("release_dates") as JArray : null;
                    string _cert = _dates != null ? _dates.Select(x => Str(x, "certification")).FirstOrDefault(x => !string.IsNullOrEmpty(x)) : null;
                    if (!string.IsNullOrEmpty(_cert))
                    {
                        return _cert;
                    }
                }
            }
            catch (Exception ex)
            {
                Loggy.Logger.DebugException("certification", ex);
            }
            return null;
        }

        /// <summary>IMDb title search (movies and series), best matches first.</summary>
        public static List<MovieInfo> Search(string keywords, string year, int maxCount)
        {
            List<MovieInfo> _result = new List<MovieInfo>();
            if (string.IsNullOrEmpty(keywords))
            {
                return _result;
            }
            foreach (string _type in new[] { "movie", "series" })
            {
                JToken _r = GetJson(string.Format("{0}/catalog/{1}/top/search={2}.json", Cinemeta, _type, Uri.EscapeDataString(keywords)));
                JArray _metas = _r != null ? _r.SelectToken("metas") as JArray : null;
                if (_metas == null)
                {
                    continue;
                }
                foreach (JToken _m in _metas)
                {
                    string _id = Str(_m, "imdb_id") ?? Str(_m, "id");
                    string _y = Str(_m, "releaseInfo") ?? Str(_m, "year");
                    _y = !string.IsNullOrEmpty(_y) && _y.Length >= 4 ? _y.Substring(0, 4) : null;
                    if (string.IsNullOrEmpty(_id) || !_id.StartsWith("tt"))
                    {
                        continue;
                    }
                    _result.Add(new MovieInfo { IMDBID = _id, Name = Str(_m, "name"), Year = _y });
                }
            }
            // the requested year first, keep the service's ranking otherwise
            if (!string.IsNullOrEmpty(year))
            {
                _result = _result.OrderBy(x => x.Year == year ? 0 : 1).ToList();
            }
            return _result.Take(Math.Max(1, maxCount)).ToList();
        }
    }
}

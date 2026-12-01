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
    /// <summary>
    /// Base for collectors that need the user's own free API key (fanart.tv, OMDb, MDBList).
    /// Without a key they show grayed out with "Needs a free API key" and a "Set up" link,
    /// and they are never queried.
    /// </summary>
    internal abstract class KeyedCollectorBase : BaseCollector
    {
        public override string ApiKeyServiceId
        {
            get { return KeyServiceId; }
        }

        protected abstract string KeyServiceId { get; }

        protected string ApiKey
        {
            get { return ApiKeys.Get(KeyServiceId); }
        }

        public override bool IsDead
        {
            get { return !ApiKeys.Has(KeyServiceId); }
        }

        public override string DeadReason
        {
            get
            {
                ApiKeyService _s = ApiKeys.GetService(KeyServiceId);
                return string.Format("Needs a free {0} API key: click \"Set up\" next to it (or Home > API keys).", _s != null ? _s.Name : CollectorName);
            }
        }

        public override Country Country
        {
            get { return Country.International; }
        }

        protected static JToken GetJson(string url)
        {
            string _json = Helpers.GetPage(url);
            if (string.IsNullOrEmpty(_json))
            {
                return null;
            }
            try
            {
                return JToken.Parse(_json);
            }
            catch (Exception ex)
            {
                Loggy.Logger.DebugException("bad JSON", ex);
                return null;
            }
        }

        protected static string Str(JToken token, string path)
        {
            if (token == null)
            {
                return null;
            }
            JToken _t = token.SelectToken(path);
            return _t == null || _t.Type == JTokenType.Null ? null : _t.ToString();
        }

        /// <summary>Movie lookup through TMDb (existing key): returns (tmdbId, imdbId, title, year) or null.</summary>
        protected string[] ResolveMovie(string keywords, string imdbID)
        {
            string _key = TheMovieDbCollector.AccessKey;
            if (!string.IsNullOrEmpty(imdbID))
            {
                JToken _f = GetJson(string.Format("https://api.themoviedb.org/3/find/{0}?api_key={1}&external_source=imdb_id", HttpUtility.UrlEncode(imdbID), _key));
                JToken _m = _f != null ? _f.SelectToken("movie_results[0]") : null;
                if (_m != null)
                {
                    return new[] { Str(_m, "id"), imdbID, Str(_m, "title"), YearOf(Str(_m, "release_date")) };
                }
            }
            if (string.IsNullOrEmpty(keywords))
            {
                return null;
            }
            string _yearParam = !string.IsNullOrEmpty(this.Year) ? "&year=" + this.Year : string.Empty;
            JToken _s = GetJson(string.Format("https://api.themoviedb.org/3/search/movie?api_key={0}&query={1}{2}", _key, HttpUtility.UrlEncode(keywords), _yearParam));
            JToken _first = _s != null ? _s.SelectToken("results[0]") : null;
            if (_first == null)
            {
                return null;
            }
            string _tmdb = Str(_first, "id");
            JToken _ext = GetJson(string.Format("https://api.themoviedb.org/3/movie/{0}/external_ids?api_key={1}", _tmdb, _key));
            return new[] { _tmdb, Str(_ext, "imdb_id"), Str(_first, "title"), YearOf(Str(_first, "release_date")) };
        }

        /// <summary>TV lookup through TMDb: returns (tvdbId, title, year) or null.</summary>
        protected string[] ResolveShow(string keywords, string imdbID)
        {
            string _key = TheMovieDbCollector.AccessKey;
            string _tmdb = null, _title = null, _year = null;
            if (!string.IsNullOrEmpty(imdbID))
            {
                JToken _f = GetJson(string.Format("https://api.themoviedb.org/3/find/{0}?api_key={1}&external_source=imdb_id", HttpUtility.UrlEncode(imdbID), _key));
                JToken _t = _f != null ? _f.SelectToken("tv_results[0]") : null;
                if (_t != null)
                {
                    _tmdb = Str(_t, "id"); _title = Str(_t, "name"); _year = YearOf(Str(_t, "first_air_date"));
                }
            }
            if (_tmdb == null && !string.IsNullOrEmpty(keywords))
            {
                JToken _s = GetJson(string.Format("https://api.themoviedb.org/3/search/tv?api_key={0}&query={1}", _key, HttpUtility.UrlEncode(keywords)));
                JToken _t = _s != null ? _s.SelectToken("results[0]") : null;
                if (_t != null)
                {
                    _tmdb = Str(_t, "id"); _title = Str(_t, "name"); _year = YearOf(Str(_t, "first_air_date"));
                }
            }
            if (_tmdb == null)
            {
                return null;
            }
            JToken _ext = GetJson(string.Format("https://api.themoviedb.org/3/tv/{0}/external_ids?api_key={1}", _tmdb, _key));
            string _tvdb = Str(_ext, "tvdb_id");
            return string.IsNullOrEmpty(_tvdb) ? null : new[] { _tvdb, _title, _year };
        }

        protected static string YearOf(string date)
        {
            return !string.IsNullOrEmpty(date) && date.Length >= 4 ? date.Substring(0, 4) : null;
        }

        protected EpisodeData DetectEpisode()
        {
            try
            {
                if (this.CurrentMovie != null)
                {
                    EpisodeData _e = EpisodeData.GetEpisodeData(this.CurrentMovie.Filename);
                    return _e != null && !string.IsNullOrEmpty(_e.Episode) ? _e : null;
                }
            }
            catch { }
            return null;
        }

        protected static double Dbl(string s)
        {
            double _d;
            return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out _d) ? _d : 0;
        }
    }
}

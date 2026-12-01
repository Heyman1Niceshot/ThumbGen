using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Web;
using Newtonsoft.Json.Linq;

namespace ThumbGen
{
    /// <summary>Trakt API v2 calls with the user's client id (header based).</summary>
    public static class TraktApi
    {
        public static JToken Get(string path)
        {
            string _key = ApiKeys.Get(ApiKeys.Trakt);
            if (string.IsNullOrEmpty(_key))
            {
                return null;
            }
            try
            {
                using (TimeoutWebClient _c = new TimeoutWebClient())
                {
                    _c.Encoding = System.Text.Encoding.UTF8;
                    _c.Headers[HttpRequestHeader.Accept] = "application/json";
                    _c.Headers["Content-Type"] = "application/json";
                    _c.Headers["trakt-api-version"] = "2";
                    _c.Headers["trakt-api-key"] = _key;
                    return JToken.Parse(_c.DownloadString("https://api.trakt.tv/" + path));
                }
            }
            catch (WebException ex)
            {
                if (ex.Response != null)
                {
                    ex.Response.Close();
                }
                Loggy.Logger.DebugException("Trakt " + path, ex);
                return null;
            }
            catch (Exception ex)
            {
                Loggy.Logger.DebugException("Trakt " + path, ex);
                return null;
            }
        }
    }

    /// <summary>
    /// Trakt (needs the user's free client id): movie info + Trakt rating; the poster comes from TMDb
    /// (Trakt itself has no images).
    /// </summary>
    [MovieCollector(BaseCollector.TRAKT)]
    internal class TraktCollector : KeyedCollectorBase
    {
        protected override string KeyServiceId
        {
            get { return ApiKeys.Trakt; }
        }

        public override string CollectorName
        {
            get { return TRAKT; }
        }

        public override string Host
        {
            get { return "https://api.trakt.tv"; }
        }

        public override bool SupportsMovieInfo
        {
            get { return true; }
        }

        public override bool SupportsIMDbSearch
        {
            get { return true; }
        }

        public override string Tooltip
        {
            get { return "Movie info and the Trakt rating. Uses your Trakt client ID."; }
        }

        public override bool GetResults(string keywords, string imdbID, bool skipImages)
        {
            if (IsDead)
            {
                return false;
            }
            try
            {
                List<JToken> _movies = new List<JToken>();
                if (!string.IsNullOrEmpty(imdbID))
                {
                    JToken _m = TraktApi.Get("movies/" + HttpUtility.UrlEncode(imdbID) + "?extended=full");
                    if (_m != null)
                    {
                        _movies.Add(_m);
                    }
                }
                if (_movies.Count == 0 && !string.IsNullOrEmpty(keywords))
                {
                    string _y = !string.IsNullOrEmpty(this.Year) ? "&years=" + this.Year : string.Empty;
                    JArray _found = TraktApi.Get("search/movie?extended=full&limit=5&query=" + Uri.EscapeDataString(keywords) + _y) as JArray;
                    if (_found != null)
                    {
                        _movies.AddRange(_found.Select(x => x.SelectToken("movie")).Where(x => x != null));
                    }
                }
                foreach (JToken _m in _movies)
                {
                    MovieInfo _info = new MovieInfo();
                    _info.Name = Str(_m, "title");
                    _info.OriginalTitle = _info.Name;
                    _info.Year = Str(_m, "year");
                    if (string.IsNullOrEmpty(_info.Name) || !IsValidYear(_info.Year))
                    {
                        continue;
                    }
                    _info.Overview = Str(_m, "overview");
                    _info.Tagline = Str(_m, "tagline");
                    _info.Runtime = Str(_m, "runtime");
                    _info.Certification = Str(_m, "certification");
                    _info.IMDBID = Str(_m, "ids.imdb");
                    _info.Homepage = Str(_m, "homepage");
                    JArray _genres = _m.SelectToken("genres") as JArray;
                    if (_genres != null)
                    {
                        _info.Genre.AddRange(_genres.Select(x => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(x.ToString())));
                    }
                    double _r = Dbl(Str(_m, "rating"));
                    if (_r > 0)
                    {
                        _info.Rating = _r.ToString("0.0", CultureInfo.InvariantCulture);
                        _info.TraktRating = Math.Round(_r * 10).ToString(CultureInfo.InvariantCulture);
                    }
                    string _trailer = Str(_m, "trailer");
                    if (!string.IsNullOrEmpty(_trailer))
                    {
                        _info.Trailer = _trailer;
                    }
                    // poster through TMDb
                    string _poster = null;
                    string _tmdb = Str(_m, "ids.tmdb");
                    if (!string.IsNullOrEmpty(_tmdb))
                    {
                        JToken _t = GetJson(string.Format("https://api.themoviedb.org/3/movie/{0}?api_key={1}", _tmdb, TheMovieDbCollector.AccessKey));
                        string _pp = Str(_t, "poster_path");
                        _poster = string.IsNullOrEmpty(_pp) ? null : "https://image.tmdb.org/t/p/original" + _pp;
                    }
                    ResultMovieItem _item = new ResultMovieItem(Str(_m, "ids.trakt"), _info.Name, _poster, CollectorName);
                    _item.MovieInfo = _info;
                    _item.CollectorMovieUrl = "https://trakt.tv/movies/" + Str(_m, "ids.slug");
                    ResultsList.Add(_item);
                }
            }
            catch (Exception ex)
            {
                Loggy.Logger.DebugException("Trakt", ex);
            }
            return ResultsList.Count != 0;
        }
    }

    /// <summary>
    /// Simkl (needs the user's free client id): movie/TV/anime info with poster and fanart.
    /// </summary>
    [MovieCollector(BaseCollector.SIMKL)]
    internal class SimklCollector : KeyedCollectorBase
    {
        private const string Api = "https://api.simkl.com";

        protected override string KeyServiceId
        {
            get { return ApiKeys.Simkl; }
        }

        public override string CollectorName
        {
            get { return SIMKL; }
        }

        public override string Host
        {
            get { return "https://api.simkl.com"; }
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
            get { return "Movie, TV and anime info with posters and fanart. Uses your Simkl client ID."; }
        }

        private static string Poster(string id)
        {
            return string.IsNullOrEmpty(id) ? null : "https://simkl.in/posters/" + id + "_m.jpg";
        }

        private static string Fanart(string id, string size)
        {
            return string.IsNullOrEmpty(id) ? null : "https://simkl.in/fanart/" + id + "_" + size + ".jpg";
        }

        public override bool GetResults(string keywords, string imdbID, bool skipImages)
        {
            if (IsDead || string.IsNullOrEmpty(keywords))
            {
                return false;
            }
            try
            {
                string _cid = ApiKey;
                JArray _found = GetJson(string.Format("{0}/search/movie?q={1}&extended=full&client_id={2}", Api, Uri.EscapeDataString(keywords), _cid)) as JArray;
                if (_found == null)
                {
                    return false;
                }
                foreach (JToken _hit in _found.Take(5))
                {
                    string _id = Str(_hit, "ids.simkl_id") ?? Str(_hit, "ids.simkl");
                    MovieInfo _info = new MovieInfo();
                    _info.Name = Str(_hit, "title");
                    _info.OriginalTitle = _info.Name;
                    _info.Year = Str(_hit, "year");
                    if (string.IsNullOrEmpty(_info.Name) || !IsValidYear(_info.Year))
                    {
                        continue;
                    }
                    JToken _full = string.IsNullOrEmpty(_id) ? null : GetJson(string.Format("{0}/movies/{1}?extended=full&client_id={2}", Api, _id, _cid));
                    if (_full != null)
                    {
                        _info.Overview = Str(_full, "overview");
                        _info.Runtime = Str(_full, "runtime");
                        _info.Certification = Str(_full, "certification");
                        _info.IMDBID = Str(_full, "ids.imdb");
                        JArray _genres = _full.SelectToken("genres") as JArray;
                        if (_genres != null)
                        {
                            _info.Genre.AddRange(_genres.Select(x => x.ToString()));
                        }
                        double _r = Dbl(Str(_full, "ratings.simkl.rating"));
                        if (_r > 0)
                        {
                            _info.Rating = _r.ToString("0.0", CultureInfo.InvariantCulture);
                        }
                        if (!skipImages)
                        {
                            string _fanart = Str(_full, "fanart");
                            if (!string.IsNullOrEmpty(_fanart))
                            {
                                BackdropItem _bi = new BackdropItem(_id, _info.IMDBID, CollectorName, Fanart(_fanart, "mobile"), Fanart(_fanart, "medium"));
                                _bi.SetSize("1920", "1080");
                                BackdropsList.Add(_bi);
                            }
                        }
                    }
                    string _posterId = Str(_full, "poster") ?? Str(_hit, "poster");
                    ResultMovieItem _item = new ResultMovieItem(_id, _info.Name, Poster(_posterId), CollectorName);
                    _item.MovieInfo = _info;
                    _item.CollectorMovieUrl = "https://simkl.com/movies/" + _id;
                    ResultsList.Add(_item);
                }
            }
            catch (Exception ex)
            {
                Loggy.Logger.DebugException("Simkl", ex);
            }
            return ResultsList.Count != 0;
        }
    }
}

using System;
using System.Linq;
using System.Web;
using Newtonsoft.Json.Linq;

namespace ThumbGen
{
    /// <summary>
    /// OMDb (www.omdbapi.com, needs the user's free API key): IMDb based movie info
    /// (plot, cast, director, writers, IMDb rating, Metascore, certification) and the poster.
    /// </summary>
    [MovieCollector(BaseCollector.OMDB)]
    internal class OmdbCollector : KeyedCollectorBase
    {
        private const string Api = "https://www.omdbapi.com/";

        protected override string KeyServiceId
        {
            get { return ApiKeys.Omdb; }
        }

        public override string CollectorName
        {
            get { return OMDB; }
        }

        public override string Host
        {
            get { return "https://www.omdbapi.com"; }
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
            get { return "Movie info from IMDb (plot, cast, IMDb rating, Metascore). Uses your OMDb key."; }
        }

        public override MovieInfo QueryMovieInfo(string imdbId)
        {
            if (IsDead || string.IsNullOrEmpty(imdbId))
            {
                return null;
            }
            JToken _m = GetJson(string.Format("{0}?i={1}&plot=full&apikey={2}", Api, HttpUtility.UrlEncode(imdbId), ApiKey));
            return IsOk(_m) ? ToMovieInfo(_m) : null;
        }

        private static bool IsOk(JToken m)
        {
            return m != null && Str(m, "Response") == "True";
        }

        private static string Clean(string s)
        {
            return string.IsNullOrEmpty(s) || s == "N/A" ? null : s;
        }

        private static void AddList(System.Collections.Generic.List<string> target, string commaList)
        {
            commaList = Clean(commaList);
            if (commaList != null)
            {
                target.AddRange(commaList.Split(',').Select(x => x.Trim()).Where(x => x.Length != 0));
            }
        }

        private MovieInfo ToMovieInfo(JToken m)
        {
            MovieInfo _info = new MovieInfo();
            _info.Name = Clean(Str(m, "Title"));
            _info.OriginalTitle = _info.Name;
            string _year = Clean(Str(m, "Year"));
            _info.Year = _year != null && _year.Length >= 4 ? _year.Substring(0, 4) : null;
            _info.IMDBID = Clean(Str(m, "imdbID"));
            _info.Overview = Clean(Str(m, "Plot"));
            _info.Rating = Clean(Str(m, "imdbRating"));
            _info.Metascore = Clean(Str(m, "Metascore"));
            _info.Certification = Clean(Str(m, "Rated"));
            string _runtime = Clean(Str(m, "Runtime"));
            _info.Runtime = _runtime != null ? _runtime.Replace(" min", string.Empty) : null;
            AddList(_info.Genre, Str(m, "Genre"));
            AddList(_info.Director, Str(m, "Director"));
            AddList(_info.Writers, Str(m, "Writer"));
            AddList(_info.Cast, Str(m, "Actors"));
            AddList(_info.Countries, Str(m, "Country"));
            AddList(_info.Studios, Str(m, "Production"));
            string _released = Clean(Str(m, "Released"));
            if (_released != null)
            {
                try
                {
                    _info.SetReleaseDate(DateTime.Parse(_released, System.Globalization.CultureInfo.InvariantCulture).ToString(FileManager.Configuration.Options.CustomDateFormat));
                }
                catch { }
            }
            // other ratings (e.g. Rotten Tomatoes) have no place in the movie sheet model yet: log them
            JArray _ratings = m.SelectToken("Ratings") as JArray;
            if (_ratings != null && _ratings.Count != 0)
            {
                Loggy.Logger.Debug("OMDb ratings for {0}: {1}", _info.Name,
                    string.Join(", ", _ratings.Select(x => Str(x, "Source") + "=" + Str(x, "Value")).ToArray()));
            }
            return _info;
        }

        public override bool GetResults(string keywords, string imdbID, bool skipImages)
        {
            if (IsDead)
            {
                return false;
            }
            try
            {
                JToken _m = null;
                if (!string.IsNullOrEmpty(imdbID))
                {
                    _m = GetJson(string.Format("{0}?i={1}&plot=full&apikey={2}", Api, HttpUtility.UrlEncode(imdbID), ApiKey));
                }
                if (!IsOk(_m) && !string.IsNullOrEmpty(keywords))
                {
                    string _y = !string.IsNullOrEmpty(this.Year) ? "&y=" + this.Year : string.Empty;
                    _m = GetJson(string.Format("{0}?t={1}{2}&plot=full&apikey={3}", Api, HttpUtility.UrlEncode(keywords), _y, ApiKey));
                }
                if (!IsOk(_m))
                {
                    return false;
                }
                MovieInfo _info = ToMovieInfo(_m);
                if (!IsValidYear(_info.Year))
                {
                    return false;
                }
                string _poster = Clean(Str(_m, "Poster"));
                // OMDb returns a 300px Amazon image; ask for a larger one
                if (_poster != null)
                {
                    _poster = System.Text.RegularExpressions.Regex.Replace(_poster, "_SX\\d+", "_SX1500");
                }
                ResultMovieItem _item = new ResultMovieItem(_info.IMDBID, _info.Name, _poster, CollectorName);
                _item.MovieInfo = _info;
                _item.CollectorMovieUrl = string.IsNullOrEmpty(_info.IMDBID) ? null : "https://www.imdb.com/title/" + _info.IMDBID + "/";
                ResultsList.Add(_item);
            }
            catch (Exception ex)
            {
                Loggy.Logger.DebugException("OMDb", ex);
            }
            return ResultsList.Count != 0;
        }
    }
}

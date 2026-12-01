using System;
using System.Globalization;
using System.Linq;
using System.Web;
using Newtonsoft.Json.Linq;

namespace ThumbGen
{
    /// <summary>
    /// MDBList (api.mdblist.com, needs the user's free API key): aggregated ratings
    /// (IMDb, Rotten Tomatoes, Metacritic, Letterboxd, Trakt...) plus basic info and poster.
    /// IMDb rating goes to Rating, Metacritic to Metascore; the others are logged because the
    /// movie sheet model has no fields for them yet.
    /// </summary>
    [MovieCollector(BaseCollector.MDBLIST)]
    internal class MdbListCollector : KeyedCollectorBase
    {
        private const string Api = "https://api.mdblist.com";

        protected override string KeyServiceId
        {
            get { return ApiKeys.MdbList; }
        }

        public override string CollectorName
        {
            get { return MDBLIST; }
        }

        public override string Host
        {
            get { return "https://api.mdblist.com"; }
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
            get { return "Ratings from IMDb, Rotten Tomatoes, Metacritic, Letterboxd, Trakt. Uses your MDBList key."; }
        }

        public override MovieInfo QueryMovieInfo(string imdbId)
        {
            if (IsDead || string.IsNullOrEmpty(imdbId))
            {
                return null;
            }
            JToken _m = GetJson(string.Format("{0}/imdb/movie/{1}?apikey={2}", Api, HttpUtility.UrlEncode(imdbId), ApiKey));
            return _m != null ? ToMovieInfo(_m, imdbId) : null;
        }

        private MovieInfo ToMovieInfo(JToken m, string imdbId)
        {
            MovieInfo _info = new MovieInfo();
            _info.Name = Str(m, "title");
            _info.OriginalTitle = _info.Name;
            _info.Year = Str(m, "year");
            _info.IMDBID = Str(m, "ids.imdb") ?? imdbId;
            _info.Overview = Str(m, "description");
            _info.Runtime = Str(m, "runtime");
            _info.Certification = Str(m, "certification");
            JArray _genres = m.SelectToken("genres") as JArray;
            if (_genres != null)
            {
                _info.Genre.AddRange(_genres.Select(x => x.Type == JTokenType.Object ? Str(x, "title") : x.ToString()).Where(x => !string.IsNullOrEmpty(x)));
            }

            JArray _ratings = m.SelectToken("ratings") as JArray;
            if (_ratings != null)
            {
                foreach (JToken _r in _ratings)
                {
                    string _source = (Str(_r, "source") ?? string.Empty).ToLowerInvariant();
                    string _value = Str(_r, "value");
                    if (string.IsNullOrEmpty(_value))
                    {
                        continue;
                    }
                    if (_source == "imdb")
                    {
                        _info.Rating = Dbl(_value).ToString("0.0", CultureInfo.InvariantCulture);
                    }
                    else if (_source == "metacritic")
                    {
                        _info.Metascore = _value;
                    }
                }
                Loggy.Logger.Debug("MDBList ratings for {0}: {1}", _info.Name,
                    string.Join(", ", _ratings.Select(x => Str(x, "source") + "=" + Str(x, "value")).ToArray()));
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
                string _imdb = imdbID;
                if (string.IsNullOrEmpty(_imdb))
                {
                    string[] _movie = ResolveMovie(keywords, null);
                    _imdb = _movie != null ? _movie[1] : null;
                }
                if (string.IsNullOrEmpty(_imdb))
                {
                    return false;
                }
                JToken _m = GetJson(string.Format("{0}/imdb/movie/{1}?apikey={2}", Api, HttpUtility.UrlEncode(_imdb), ApiKey));
                if (_m == null)
                {
                    return false;
                }
                MovieInfo _info = ToMovieInfo(_m, _imdb);
                if (string.IsNullOrEmpty(_info.Name) || !IsValidYear(_info.Year))
                {
                    return false;
                }
                ResultMovieItem _item = new ResultMovieItem(_info.IMDBID, _info.Name, Str(_m, "poster"), CollectorName);
                _item.MovieInfo = _info;
                _item.CollectorMovieUrl = "https://mdblist.com/movie/" + _info.IMDBID;
                ResultsList.Add(_item);
            }
            catch (Exception ex)
            {
                Loggy.Logger.DebugException("MDBList", ex);
            }
            return ResultsList.Count != 0;
        }
    }
}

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
    /// Filmweb.pl (Polish). Rewritten against the JSON API the website itself uses
    /// (/api/v1/live/search, /title/{id}/info, /film/{id}/preview, /description, /rating).
    /// </summary>
    [MovieCollector(BaseCollector.FILMWEB)]
    internal class FilmWebCollector : BaseCollector
    {
        private const string Api = "https://www.filmweb.pl/api/v1";
        private const string PosterBase = "https://fwcdn.pl/fpo";
        private const int MaxResults = 8;

        public override Country Country
        {
            get { return Country.Poland; }
        }

        public override string Host
        {
            get { return "https://www.filmweb.pl"; }
        }

        public override string CollectorName
        {
            get { return FILMWEB; }
        }

        public override bool SupportsMovieInfo
        {
            get { return true; }
        }

        private static JToken GetJson(string url)
        {
            string _s = Helpers.GetPage(url);
            if (string.IsNullOrEmpty(_s))
            {
                return null;
            }
            try
            {
                return JToken.Parse(_s);
            }
            catch
            {
                return null;
            }
        }

        private static string Str(JToken t, string path)
        {
            JToken _v = t != null ? t.SelectToken(path) : null;
            return _v == null || _v.Type == JTokenType.Null ? null : _v.ToString();
        }

        // "[person=87]Keanu Reeves[/person]" -> "Keanu Reeves"
        private static string CleanMarkup(string s)
        {
            return string.IsNullOrEmpty(s) ? s : Regex.Replace(s, "\\[/?[a-z]+(=[^\\]]*)?\\]", string.Empty).Trim();
        }

        public override bool GetResults(string keywords, string imdbID, bool skipImages)
        {
            if (string.IsNullOrEmpty(keywords))
            {
                return false;
            }
            JToken _search = GetJson(string.Format("{0}/live/search?query={1}", Api, Uri.EscapeDataString(keywords)));
            JArray _hits = _search != null ? _search.SelectToken("searchHits") as JArray : null;
            if (_hits == null)
            {
                return false;
            }

            foreach (JToken _hit in _hits.Where(x => Str(x, "type") == "film" || Str(x, "type") == "serial").Take(MaxResults))
            {
                if (FileManager.CancellationPending)
                {
                    break;
                }
                try
                {
                    string _id = Str(_hit, "id");
                    string _kind = Str(_hit, "type");
                    JToken _infoJson = GetJson(string.Format("{0}/title/{1}/info", Api, _id));
                    if (_infoJson == null)
                    {
                        continue;
                    }
                    MovieInfo _info = new MovieInfo();
                    _info.Name = Str(_infoJson, "title");
                    _info.OriginalTitle = Str(_infoJson, "originalTitle") ?? _info.Name;
                    _info.Year = Str(_infoJson, "year");
                    if (string.IsNullOrEmpty(_info.Name) || !IsValidYear(_info.Year))
                    {
                        continue;
                    }

                    JToken _preview = GetJson(string.Format("{0}/{1}/{2}/preview", Api, _kind, _id));
                    if (_preview != null)
                    {
                        _info.Overview = CleanMarkup(Str(_preview, "plot.synopsis"));
                        _info.Director.AddRange(((_preview.SelectToken("directors") as JArray) ?? new JArray()).Select(x => Str(x, "name")).Where(x => !string.IsNullOrEmpty(x)));
                        _info.Cast.AddRange(((_preview.SelectToken("mainCast") as JArray) ?? new JArray()).Select(x => Str(x, "name")).Where(x => !string.IsNullOrEmpty(x)));
                        _info.Genre.AddRange(((_preview.SelectToken("genres") as JArray) ?? new JArray()).Select(x => Str(x, "name.text") ?? Str(x, "name")).Where(x => !string.IsNullOrEmpty(x)));
                        _info.Countries.AddRange(((_preview.SelectToken("countries") as JArray) ?? new JArray()).Select(x => Str(x, "name")).Where(x => !string.IsNullOrEmpty(x)));
                        string _duration = Str(_preview, "duration");
                        if (!string.IsNullOrEmpty(_duration) && _duration != "0")
                        {
                            _info.Runtime = _duration;
                        }
                    }
                    // the longer description, when there is one
                    JToken _desc = GetJson(string.Format("{0}/{1}/{2}/description", Api, _kind, _id));
                    string _long = CleanMarkup(Str(_desc, "synopsis"));
                    if (!string.IsNullOrEmpty(_long))
                    {
                        _info.Overview = _long;
                    }
                    JToken _rating = GetJson(string.Format("{0}/{1}/{2}/rating", Api, _kind, _id));
                    double _rate;
                    if (double.TryParse(Str(_rating, "rate"), NumberStyles.Float, CultureInfo.InvariantCulture, out _rate) && _rate > 0)
                    {
                        _info.Rating = _rate.ToString("0.#", CultureInfo.InvariantCulture);
                    }

                    // posterPath "/06/28/628/7685907_1.$.jpg": $ = size index, 3 is the largest public size
                    string _posterPath = Str(_infoJson, "posterPath");
                    string _poster = string.IsNullOrEmpty(_posterPath) ? null : PosterBase + _posterPath.Replace("$", "3");

                    ResultMovieItem _item = new ResultMovieItem(_id, _info.Name, _poster, CollectorName);
                    _item.MovieInfo = _info;
                    _item.CollectorMovieUrl = string.Format("{0}/{1}/x-{2}-{3}", Host, _kind == "serial" ? "serial" : "film", _info.Year, _id);
                    ResultsList.Add(_item);
                }
                catch (Exception ex)
                {
                    Loggy.Logger.DebugException("Filmweb", ex);
                }
            }
            return ResultsList.Count != 0;
        }
    }
}

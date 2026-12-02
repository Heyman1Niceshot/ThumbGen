using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Web;
using Newtonsoft.Json.Linq;

namespace ThumbGen
{
    /// <summary>
    /// TheMovieDB TV (api.themoviedb.org/3, same key as the TheMovieDB.org collector).
    /// TV shows only: show + episode info, posters, season poster, backdrops.
    /// </summary>
    [MovieCollector(BaseCollector.THEMOVIEDBTV)]
    internal class TheMovieDbTVCollector : TvJsonCollectorBase
    {
        private const string Api = "https://api.themoviedb.org/3";
        private const string ImageBase = "https://image.tmdb.org/t/p/";

        public override string CollectorName
        {
            get { return THEMOVIEDBTV; }
        }

        public override string Host
        {
            get { return "https://api.themoviedb.org"; }
        }

        public override string Tooltip
        {
            get { return "TV shows only (file names like Show S01E01), from TheMovieDB.org."; }
        }

        private static string Language
        {
            get
            {
                string _l = FileManager.Configuration.Options.MovieSheetsOptions.TVShowsLanguage;
                return string.IsNullOrEmpty(_l) ? "en" : _l;
            }
        }

        private static string Url(string path, string extra)
        {
            return string.Format("{0}/{1}?api_key={2}&language={3}{4}", Api, path, TheMovieDbCollector.AccessKey, Language,
                string.IsNullOrEmpty(extra) ? string.Empty : "&" + extra);
        }

        protected override bool SearchShows(string keywords, string imdbID, bool skipImages)
        {
            List<string> _ids = new List<string>();
            if (!string.IsNullOrEmpty(imdbID))
            {
                JToken _found = GetJson(Url("find/" + HttpUtility.UrlEncode(imdbID), "external_source=imdb_id"));
                JArray _tv = _found != null ? _found.SelectToken("tv_results") as JArray : null;
                if (_tv != null)
                {
                    _ids.AddRange(_tv.Select(x => Str(x, "id")).Where(x => !string.IsNullOrEmpty(x)));
                }
            }
            if (_ids.Count == 0 && !string.IsNullOrEmpty(keywords))
            {
                JToken _found = GetJson(Url("search/tv", "query=" + HttpUtility.UrlEncode(keywords)));
                JArray _results = _found != null ? _found.SelectToken("results") as JArray : null;
                if (_results != null)
                {
                    _ids.AddRange(_results.Take(MaxShows).Select(x => Str(x, "id")).Where(x => !string.IsNullOrEmpty(x)));
                }
            }

            foreach (string _id in _ids.Distinct())
            {
                if (FileManager.CancellationPending)
                {
                    break;
                }
                ProcessShow(_id, skipImages);
            }
            return ResultsList.Count != 0;
        }

        private void ProcessShow(string id, bool skipImages)
        {
            JToken _show = GetJson(Url("tv/" + id, "append_to_response=credits,external_ids,content_ratings"));
            if (_show == null)
            {
                return;
            }

            MovieInfo _info = new MovieInfo();
            _info.Name = Str(_show, "name");
            _info.OriginalTitle = Str(_show, "original_name") ?? _info.Name;
            _info.Year = YearOf(Str(_show, "first_air_date"));
            if (!IsValidYear(_info.Year))
            {
                return;
            }
            _info.Overview = Str(_show, "overview");
            _info.Tagline = Str(_show, "tagline");
            _info.Homepage = Str(_show, "homepage");
            _info.IMDBID = Str(_show, "external_ids.imdb_id");
            _info.TVDBID = Str(_show, "external_ids.tvdb_id");
            string _vote = Str(_show, "vote_average");
            double _v;
            if (double.TryParse(_vote, NumberStyles.Float, CultureInfo.InvariantCulture, out _v) && _v > 0)
            {
                _info.Rating = _v.ToString("0.#", CultureInfo.InvariantCulture);
            }
            JArray _runtime = _show.SelectToken("episode_run_time") as JArray;
            if (_runtime != null && _runtime.Count != 0)
            {
                _info.Runtime = _runtime[0].ToString();
            }
            try
            {
                _info.SetReleaseDate(FormatDate(Str(_show, "first_air_date")));
            }
            catch { }
            AddNames(_info.Genre, _show.SelectToken("genres"), "name");
            AddNames(_info.Studios, _show.SelectToken("networks"), "name");
            AddNames(_info.Countries, _show.SelectToken("production_countries"), "name");
            AddNames(_info.Cast, _show.SelectToken("credits.cast"), "name");
            JArray _ratings = _show.SelectToken("content_ratings.results") as JArray;
            if (_ratings != null)
            {
                JToken _us = _ratings.FirstOrDefault(x => Str(x, "iso_3166_1") == "US") ?? _ratings.FirstOrDefault();
                _info.Certification = Str(_us, "rating");
            }

            // current season: episode list + details + season poster
            string _seasonPoster = null;
            if (SeasonNumber >= 0)
            {
                JToken _season = GetJson(Url(string.Format("tv/{0}/season/{1}", id, SeasonNumber), null));
                JArray _episodes = _season != null ? _season.SelectToken("episodes") as JArray : null;
                if (_episodes != null)
                {
                    SetEpisodes(_info, _episodes.Select(x => new EpisodeInfo
                    {
                        Number = ParseInt(Str(x, "episode_number")),
                        Name = Str(x, "name"),
                        Plot = Str(x, "overview"),
                        AirDate = Str(x, "air_date"),
                        Directors = Names(x.SelectToken("crew"), "Director"),
                        Writers = Names(x.SelectToken("crew"), "Writer"),
                        GuestStars = Names(x.SelectToken("guest_stars"), null)
                    }).Where(x => x.Number > 0));
                }
                string _sp = Str(_season, "poster_path");
                _seasonPoster = string.IsNullOrEmpty(_sp) ? null : ImageBase + "original" + _sp;
            }

            string _showUrl = string.Format("https://www.themoviedb.org/tv/{0}", id);

            // include_image_language: posters in the chosen language, English and text-less ones
            JToken _images = GetJson(Url(string.Format("tv/{0}/images", id), "include_image_language=" + Language + ",en,null"));
            JArray _posters = _images != null ? _images.SelectToken("posters") as JArray : null;
            if (_posters != null && _posters.Count != 0)
            {
                foreach (JToken _p in _posters.OrderByDescending(x => Dbl(Str(x, "vote_average"))).Take(MaxPosters))
                {
                    AddPoster(id, _info, ImageBase + "original" + Str(_p, "file_path"), -1, _showUrl);
                }
            }
            else
            {
                string _pp = Str(_show, "poster_path");
                if (!string.IsNullOrEmpty(_pp))
                {
                    AddPoster(id, _info, ImageBase + "original" + _pp, -1, _showUrl);
                }
            }
            AddPoster(id, _info, _seasonPoster, SeasonNumber, _showUrl);

            JArray _backdrops = _images != null ? _images.SelectToken("backdrops") as JArray : null;
            if (!skipImages && _backdrops != null)
            {
                foreach (JToken _b in _backdrops.OrderByDescending(x => Dbl(Str(x, "vote_average"))).Take(MaxBackdrops))
                {
                    string _path = Str(_b, "file_path");
                    AddBackdrop(id, _info.IMDBID, ImageBase + "w780" + _path, ImageBase + "original" + _path,
                        Str(_b, "width"), Str(_b, "height"), false);
                }
            }
        }

        private static void AddNames(List<string> target, JToken array, string field)
        {
            JArray _a = array as JArray;
            if (_a != null)
            {
                target.AddRange(_a.Select(x => Str(x, field)).Where(x => !string.IsNullOrEmpty(x)).Distinct());
            }
        }

        private static List<string> Names(JToken array, string job)
        {
            JArray _a = array as JArray;
            if (_a == null)
            {
                return null;
            }
            return _a.Where(x => job == null || Str(x, "job") == job)
                     .Select(x => Str(x, "name")).Where(x => !string.IsNullOrEmpty(x)).Distinct().ToList();
        }

        private static int ParseInt(string s)
        {
            int _i;
            return int.TryParse(s, out _i) ? _i : 0;
        }

        private static double Dbl(string s)
        {
            double _d;
            return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out _d) ? _d : 0;
        }
    }
}

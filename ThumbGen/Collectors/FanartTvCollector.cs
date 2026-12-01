using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace ThumbGen
{
    /// <summary>
    /// fanart.tv (webservice.fanart.tv/v3, needs the user's free personal API key).
    /// Images only: movie posters + backgrounds; for TV files show posters, season posters,
    /// backgrounds and banners. Ids are resolved through TMDb.
    /// </summary>
    [MovieCollector(BaseCollector.FANARTTV)]
    internal class FanartTvCollector : KeyedCollectorBase
    {
        private const string Api = "https://webservice.fanart.tv/v3";
        private const int MaxPosters = 20;
        private const int MaxBackdrops = 20;

        protected override string KeyServiceId
        {
            get { return ApiKeys.FanartTv; }
        }

        public override string CollectorName
        {
            get { return FANARTTV; }
        }

        public override string Host
        {
            get { return "https://webservice.fanart.tv"; }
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
            get { return "High quality posters and backgrounds (movies and TV). Uses your fanart.tv key."; }
        }

        // https://assets.fanart.tv/fanart/... -> smaller preview for thumbnails
        private static string Preview(string url)
        {
            return string.IsNullOrEmpty(url) ? url : url.Replace("/fanart/", "/preview/");
        }

        private static IEnumerable<JToken> Images(JToken root, string type, string lang)
        {
            JArray _a = root.SelectToken(type) as JArray;
            if (_a == null)
            {
                return Enumerable.Empty<JToken>();
            }
            // preferred language first, then English, then text-less, by likes
            return _a.OrderByDescending(x => Str(x, "lang") == lang ? 3 : Str(x, "lang") == "en" ? 2 : Str(x, "lang") == "00" ? 1 : 0)
                     .ThenByDescending(x => Dbl(Str(x, "likes")));
        }

        public override bool GetResults(string keywords, string imdbID, bool skipImages)
        {
            if (IsDead)
            {
                return false;
            }
            string _lang = FileManager.Configuration.Options.MovieSheetsOptions.TVShowsLanguage;
            if (string.IsNullOrEmpty(_lang))
            {
                _lang = "en";
            }

            try
            {
                EpisodeData _ep = DetectEpisode();
                if (_ep != null)
                {
                    return GetTvResults(keywords, imdbID, skipImages, _ep, _lang);
                }

                string[] _movie = ResolveMovie(keywords, imdbID);
                if (_movie == null)
                {
                    return false;
                }
                JToken _root = GetJson(string.Format("{0}/movies/{1}?api_key={2}", Api, _movie[0], ApiKey));
                if (_root == null)
                {
                    return false;
                }
                MovieInfo _info = new MovieInfo { Name = _movie[2] ?? Str(_root, "name"), Year = _movie[3], IMDBID = _movie[1] };
                string _url = string.Format("https://fanart.tv/movie/{0}", _movie[0]);
                foreach (JToken _p in Images(_root, "movieposter", _lang).Take(MaxPosters))
                {
                    AddPoster(_movie[0], _info, Str(_p, "url"), _url, -1);
                }
                if (!skipImages)
                {
                    foreach (JToken _b in Images(_root, "moviebackground", _lang).Take(MaxBackdrops))
                    {
                        AddBackdrop(_movie[0], _info.IMDBID, Str(_b, "url"), false, null, null);
                    }
                }
            }
            catch (Exception ex)
            {
                Loggy.Logger.DebugException("fanart.tv", ex);
            }
            return ResultsList.Count != 0;
        }

        private bool GetTvResults(string keywords, string imdbID, bool skipImages, EpisodeData ep, string lang)
        {
            string[] _show = ResolveShow(keywords, imdbID);
            if (_show == null)
            {
                return false;
            }
            JToken _root = GetJson(string.Format("{0}/tv/{1}?api_key={2}", Api, _show[0], ApiKey));
            if (_root == null)
            {
                return false;
            }
            MovieInfo _info = new MovieInfo { Name = _show[1] ?? Str(_root, "name"), Year = _show[2], TVDBID = _show[0] };
            string _url = string.Format("https://fanart.tv/series/{0}", _show[0]);
            foreach (JToken _p in Images(_root, "tvposter", lang).Take(MaxPosters))
            {
                AddPoster(_show[0], _info, Str(_p, "url"), _url, -1);
            }
            int _season;
            if (int.TryParse(ep.Season, out _season))
            {
                foreach (JToken _p in Images(_root, "seasonposter", lang).Where(x => Str(x, "season") == ep.Season || Str(x, "season") == _season.ToString()).Take(5))
                {
                    AddPoster(_show[0], _info, Str(_p, "url"), _url, _season);
                }
            }
            if (!skipImages)
            {
                foreach (JToken _b in Images(_root, "showbackground", lang).Take(MaxBackdrops))
                {
                    AddBackdrop(_show[0], null, Str(_b, "url"), false, ep.Season, ep.Episode);
                }
                foreach (JToken _b in Images(_root, "tvbanner", lang).Take(5))
                {
                    AddBackdrop(_show[0], null, Str(_b, "url"), true, ep.Season, ep.Episode);
                }
            }
            return ResultsList.Count != 0;
        }

        private void AddPoster(string id, MovieInfo info, string url, string pageUrl, int season)
        {
            if (string.IsNullOrEmpty(url))
            {
                return;
            }
            ResultMovieItem _item = new ResultMovieItem(id, info.Name, url, CollectorName);
            _item.MovieInfo = info;
            _item.CollectorMovieUrl = pageUrl;
            if (season >= 0)
            {
                _item.Season = season;
                _item.IsSeasonCover = true;
                _item.ExtraText = string.Format(" [Season {0}]", season);
            }
            ResultsList.Add(_item);
        }

        private void AddBackdrop(string id, string imdbId, string url, bool banner, string season, string episode)
        {
            if (string.IsNullOrEmpty(url))
            {
                return;
            }
            BackdropItem _bi = new BackdropItem(id, imdbId, CollectorName, Preview(url), url);
            _bi.IsBanner = banner;
            _bi.Season = season;
            _bi.Episode = episode;
            _bi.SetSize(banner ? "1000" : "1920", banner ? "185" : "1080");
            BackdropsList.Add(_bi);
        }
    }
}

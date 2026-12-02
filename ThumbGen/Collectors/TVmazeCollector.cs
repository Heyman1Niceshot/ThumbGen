using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Web;
using Newtonsoft.Json.Linq;

namespace ThumbGen
{
    /// <summary>
    /// TVmaze (https://www.tvmaze.com/api): free, no API key. TV shows only:
    /// show + episode info, show posters, season posters and backgrounds.
    /// </summary>
    [MovieCollector(BaseCollector.TVMAZE)]
    internal class TVmazeCollector : TvJsonCollectorBase
    {
        private const string Api = "https://api.tvmaze.com";

        public override string CollectorName
        {
            get { return TVMAZE; }
        }

        public override string Host
        {
            get { return "https://api.tvmaze.com"; }
        }

        public override string Tooltip
        {
            get { return "TV shows only (file names like Show S01E01). Free, no API key."; }
        }

        protected override bool SearchShows(string keywords, string imdbID, bool skipImages)
        {
            List<string> _ids = new List<string>();

            if (!string.IsNullOrEmpty(imdbID))
            {
                // redirects to /shows/{id}
                JToken _show = GetJson(string.Format("{0}/lookup/shows?imdb={1}", Api, HttpUtility.UrlEncode(imdbID)));
                string _id = Str(_show, "id");
                if (!string.IsNullOrEmpty(_id))
                {
                    _ids.Add(_id);
                }
            }
            if (_ids.Count == 0 && !string.IsNullOrEmpty(keywords))
            {
                JArray _found = GetJson(string.Format("{0}/search/shows?q={1}", Api, HttpUtility.UrlEncode(keywords))) as JArray;
                if (_found != null)
                {
                    _ids.AddRange(_found.Take(MaxShows).Select(x => Str(x, "show.id")).Where(x => !string.IsNullOrEmpty(x)));
                }
            }

            foreach (string _id in _ids)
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
            JToken _show = GetJson(string.Format("{0}/shows/{1}?embed[]=episodes&embed[]=cast&embed[]=seasons&embed[]=crew", Api, id));
            if (_show == null)
            {
                return;
            }

            MovieInfo _info = new MovieInfo();
            _info.Name = Str(_show, "name");
            _info.OriginalTitle = _info.Name;
            _info.Year = YearOf(Str(_show, "premiered"));
            if (!IsValidYear(_info.Year))
            {
                return;
            }
            _info.Overview = StripHtml(Str(_show, "summary"));
            _info.IMDBID = Str(_show, "externals.imdb");
            _info.TVDBID = Str(_show, "externals.thetvdb");
            _info.Rating = Str(_show, "rating.average");
            _info.Runtime = Str(_show, "runtime") ?? Str(_show, "averageRuntime");
            _info.Homepage = Str(_show, "officialSite");
            string _network = Str(_show, "network.name") ?? Str(_show, "webChannel.name");
            if (!string.IsNullOrEmpty(_network))
            {
                _info.Studios.Add(_network);
            }
            string _country = Str(_show, "network.country.name");
            if (!string.IsNullOrEmpty(_country))
            {
                _info.Countries.Add(_country);
            }
            JArray _genres = _show.SelectToken("genres") as JArray;
            if (_genres != null)
            {
                _info.Genre.AddRange(_genres.Select(x => x.ToString()));
            }
            JArray _cast = _show.SelectToken("_embedded.cast") as JArray;
            if (_cast != null)
            {
                _info.Cast.AddRange(_cast.Select(x => Str(x, "person.name")).Where(x => !string.IsNullOrEmpty(x)).Distinct());
            }
            try
            {
                _info.SetReleaseDate(FormatDate(Str(_show, "premiered")));
            }
            catch { }

            // episodes of the current season
            JArray _episodes = _show.SelectToken("_embedded.episodes") as JArray;
            if (_episodes != null)
            {
                var _season = _episodes.Where(x => Str(x, "season") == SeasonNumber.ToString(CultureInfo.InvariantCulture))
                    .Select(x => new EpisodeInfo
                    {
                        Number = ParseInt(Str(x, "number")),
                        Name = Str(x, "name"),
                        Plot = StripHtml(Str(x, "summary")),
                        AirDate = Str(x, "airdate")
                    })
                    .Where(x => x.Number > 0)
                    .ToList();
                SetEpisodes(_info, _season);
            }

            string _showUrl = Str(_show, "url");

            // posters: show posters (best first), then the current season's poster
            JArray _images = GetJson(string.Format("{0}/shows/{1}/images", Api, id)) as JArray;
            if (_images != null)
            {
                foreach (JToken _img in _images.Where(x => Str(x, "type") == "poster")
                                               .OrderByDescending(x => Str(x, "main") == "True")
                                               .Take(MaxPosters))
                {
                    AddPoster(id, _info, Str(_img, "resolutions.original.url"), -1, _showUrl);
                }
                if (!skipImages)
                {
                    foreach (JToken _img in _images.Where(x => Str(x, "type") == "background" || Str(x, "type") == "banner").Take(MaxBackdrops))
                    {
                        AddBackdrop(id, _info.IMDBID,
                            Str(_img, "resolutions.medium.url"), Str(_img, "resolutions.original.url"),
                            Str(_img, "resolutions.original.width"), Str(_img, "resolutions.original.height"),
                            Str(_img, "type") == "banner");
                    }
                }
            }
            else
            {
                AddPoster(id, _info, Str(_show, "image.original"), -1, _showUrl);
            }

            JArray _seasons = _show.SelectToken("_embedded.seasons") as JArray;
            if (_seasons != null)
            {
                JToken _current = _seasons.FirstOrDefault(x => Str(x, "number") == SeasonNumber.ToString(CultureInfo.InvariantCulture));
                if (_current != null)
                {
                    AddPoster(id, _info, Str(_current, "image.original"), SeasonNumber, _showUrl);
                }
            }
        }

        private static int ParseInt(string s)
        {
            int _i;
            return int.TryParse(s, out _i) ? _i : 0;
        }
    }
}

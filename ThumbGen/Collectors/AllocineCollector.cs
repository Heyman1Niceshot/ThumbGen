using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using Newtonsoft.Json.Linq;

namespace ThumbGen.Collectors
{
    /// <summary>
    /// AlloCiné (French). The old partner API (api.allocine.fr) is gone; rewritten against the website:
    /// its autocomplete JSON for the search, and the film page's schema.org data for the info
    /// (French title and plot, director, cast, genres, rating, poster).
    /// </summary>
    [MovieCollector(BaseCollector.ALLOCINE)]
    internal class AllocineCollector : BaseCollector
    {
        private const string ImageHost = "https://fr.web.img6.acsta.net";
        private const int MaxResults = 6;

        public override string CollectorName
        {
            get { return BaseCollector.ALLOCINE; }
        }

        public override Country Country
        {
            get { return ThumbGen.Country.France; }
        }

        public override string Host
        {
            get { return "https://www.allocine.fr"; }
        }

        public override bool SupportsMovieInfo
        {
            get { return true; }
        }

        public override bool GetResults(string keywords, string imdbID, bool skipImages)
        {
            if (string.IsNullOrEmpty(keywords))
            {
                return false;
            }
            JToken _json = null;
            try
            {
                using (TimeoutWebClient _c = new TimeoutWebClient())
                {
                    _c.Encoding = System.Text.Encoding.UTF8;
                    _c.Headers[HttpRequestHeader.Accept] = "application/json";
                    _c.Headers[HttpRequestHeader.AcceptLanguage] = "fr-FR,fr;q=0.9";
                    _json = JToken.Parse(_c.DownloadString(Host + "/_/autocomplete/" + Uri.EscapeDataString(keywords)));
                }
            }
            catch (WebException ex)
            {
                if (ex.Response != null)
                {
                    ex.Response.Close();
                }
                Loggy.Logger.DebugException("AlloCine search", ex);
            }
            catch (Exception ex)
            {
                Loggy.Logger.DebugException("AlloCine search", ex);
            }
            JArray _results = _json != null ? _json.SelectToken("results") as JArray : null;
            if (_results == null)
            {
                return false;
            }

            foreach (JToken _r in _results.Where(x => (string)x["entity_type"] == "movie" || (string)x["entity_type"] == "series").Take(MaxResults * 2))
            {
                if (FileManager.CancellationPending || ResultsList.Count >= MaxResults)
                {
                    break;
                }
                string _year = _r.SelectToken("data.year") != null ? _r.SelectToken("data.year").ToString() : null;
                if (string.IsNullOrEmpty(_year) || !IsValidYear(_year))
                {
                    continue;
                }
                // the autocomplete is sorted by popularity: keep titles that actually contain the words
                string _label = (string)_r["label"] ?? string.Empty;
                string _original = (string)_r["original_label"] ?? string.Empty;
                string _k = keywords.ToLowerInvariant();
                if (!_label.ToLowerInvariant().Contains(_k) && !_original.ToLowerInvariant().Contains(_k) &&
                    !_k.Split(' ').Where(x => x.Length > 2).All(w => (_label + " " + _original).ToLowerInvariant().Contains(w)))
                {
                    continue;
                }
                try
                {
                    string _id = (string)_r["entity_id"];
                    bool _series = (string)_r["entity_type"] == "series";
                    string _url = string.Format(_series ? "{0}/series/ficheserie_gen_cserie={1}.html" : "{0}/film/fichefilm_gen_cfilm={1}.html", Host, _id);
                    MovieInfo _info = new MovieInfo();
                    _info.Name = _label;
                    _info.OriginalTitle = string.IsNullOrEmpty(_original) ? _label : _original;
                    _info.Year = _year;

                    string _page = Helpers.GetPage(_url);
                    string _image = PageMeta.FillMovieInfo(PageMeta.FindJsonLd(_page, "Movie", "TVSeries"), _info);
                    _info.Name = _label;   // keep the French title from the search
                    _info.Year = _year;
                    if (string.IsNullOrEmpty(_info.Overview))
                    {
                        _info.Overview = PageMeta.FirstMeta(_page, "og:description");
                    }
                    string _posterPath = _r.SelectToken("data.poster_path") != null ? _r.SelectToken("data.poster_path").ToString() : null;
                    string _poster = !string.IsNullOrEmpty(_posterPath) ? ImageHost + _posterPath : (_image ?? PageMeta.FirstMeta(_page, "og:image"));
                    // AlloCiné uses a grey placeholder ("empty_portrait.png") when there is no poster
                    if (!string.IsNullOrEmpty(_poster) && _poster.Contains("/empty/"))
                    {
                        _poster = null;
                    }

                    ResultMovieItem _item = new ResultMovieItem(_id, _info.Name, _poster, CollectorName);
                    _item.MovieInfo = _info;
                    _item.CollectorMovieUrl = _url;
                    ResultsList.Add(_item);
                }
                catch (Exception ex)
                {
                    Loggy.Logger.DebugException("AlloCine", ex);
                }
            }
            return ResultsList.Count != 0;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web;

namespace ThumbGen
{
    /// <summary>
    /// movieplayer.it (Italian). Rewritten for today's site: https search, movie pages read through their
    /// schema.org Movie data (title, year, plot, genres, director, cast, runtime, rating, poster).
    /// </summary>
    [MovieCollector(BaseCollector.MOVIEPLAYERIT)]
    internal class MoviePlayerITCollector : BaseCollector
    {
        private const int MaxResults = 8;

        public override Country Country
        {
            get { return Country.Italy; }
        }

        public override string Host
        {
            get { return "https://movieplayer.it"; }
        }

        public override string CollectorName
        {
            get { return MOVIEPLAYERIT; }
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
            string _page = Helpers.GetPage(string.Format("{0}/ricerca/?q={1}", Host, HttpUtility.UrlEncode(keywords)));
            if (string.IsNullOrEmpty(_page))
            {
                return false;
            }
            // <a href="/film/matrix_73/" class="stretched-link ...">Matrix</a>
            List<string> _links = Regex.Matches(_page, "<a href=\"(?<l>/film/[^\"/]+_\\d+/)\" class=\"stretched-link", RegexOptions.IgnoreCase)
                .Cast<Match>().Select(m => m.Groups["l"].Value).Distinct().Take(MaxResults).ToList();

            foreach (string _rel in _links)
            {
                if (FileManager.CancellationPending)
                {
                    break;
                }
                try
                {
                    string _url = Host + _rel;
                    string _movie = Helpers.GetPage(_url);
                    var _ld = PageMeta.FindJsonLd(_movie, "Movie");
                    if (_ld == null)
                    {
                        continue;
                    }
                    MovieInfo _info = new MovieInfo();
                    string _image = PageMeta.FillMovieInfo(_ld, _info);
                    if (string.IsNullOrEmpty(_image))
                    {
                        _image = PageMeta.FirstMeta(_movie, "og:image");
                    }
                    if (string.IsNullOrEmpty(_info.Name) || !IsValidYear(_info.Year))
                    {
                        continue;
                    }
                    string _id = Regex.Match(_rel, "_(\\d+)/$").Groups[1].Value;
                    ResultMovieItem _item = new ResultMovieItem(_id, _info.Name, _image, CollectorName);
                    _item.MovieInfo = _info;
                    _item.CollectorMovieUrl = _url;
                    ResultsList.Add(_item);
                }
                catch (Exception ex)
                {
                    Loggy.Logger.DebugException("movieplayer.it " + _rel, ex);
                }
            }
            return ResultsList.Count != 0;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web;

namespace ThumbGen
{
    /// <summary>
    /// PORT.hu (Hungarian). Rewritten for today's site: https search (/kereso), movie pages read through
    /// their schema.org data and OpenGraph/video meta tags (title, year, plot, cast, runtime, rating, poster).
    /// </summary>
    [MovieCollector(BaseCollector.PORTHU)]
    internal class PortHuCollector : BaseCollector
    {
        private const int MaxResults = 8;

        public override Country Country
        {
            get { return Country.Hungary; }
        }

        public override string Host
        {
            get { return "https://port.hu"; }
        }

        public override string CollectorName
        {
            get { return PORTHU; }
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
            string _page = Helpers.GetPage(string.Format("{0}/kereso?q={1}", Host, HttpUtility.UrlEncode(keywords)));
            if (string.IsNullOrEmpty(_page))
            {
                return false;
            }
            // <a class="title" href="/adatlap/film/tv/matrix-the-matrix/movie-7241"> Mátrix </a> <label class="summary"> amerikai sci-fi, 1999
            MatchCollection _matches = Regex.Matches(_page,
                "<a class=\"title\" href=\"(?<l>/adatlap/film/[^\"]+/movie-(?<id>\\d+))\">\\s*(?<t>[^<]+?)\\s*</a>\\s*<label class=\"summary\">\\s*(?<s>[^<]*?)(?<y>\\d{4})?\\s*<",
                RegexOptions.IgnoreCase | RegexOptions.Singleline);
            List<string> _seen = new List<string>();

            foreach (Match _m in _matches)
            {
                if (FileManager.CancellationPending || _seen.Count >= MaxResults)
                {
                    break;
                }
                string _id = _m.Groups["id"].Value;
                if (_seen.Contains(_id))
                {
                    continue;
                }
                _seen.Add(_id);
                string _year = _m.Groups["y"].Success ? _m.Groups["y"].Value : null;
                if (!string.IsNullOrEmpty(_year) && !IsValidYear(_year))
                {
                    continue;
                }
                try
                {
                    string _url = Host + _m.Groups["l"].Value;
                    string _movie = Helpers.GetPage(_url);
                    if (string.IsNullOrEmpty(_movie))
                    {
                        continue;
                    }
                    MovieInfo _info = new MovieInfo();
                    _info.Year = _year ?? PageMeta.FirstMeta(_movie, "video:release_date");
                    string _image = PageMeta.FillMovieInfo(PageMeta.FindJsonLd(_movie, "Movie", "TVSeries"), _info);
                    _info.Name = _info.Name ?? PageMeta.FirstMeta(_movie, "og:title") ?? HttpUtility.HtmlDecode(_m.Groups["t"].Value);
                    if (string.IsNullOrEmpty(_info.Overview))
                    {
                        _info.Overview = PageMeta.FirstMeta(_movie, "og:description");
                    }
                    if (string.IsNullOrEmpty(_info.Runtime))
                    {
                        _info.Runtime = PageMeta.FirstMeta(_movie, "video:duration");
                    }
                    if (_info.Cast.Count == 0)
                    {
                        _info.Cast.AddRange(PageMeta.Meta(_movie, "video:actor").Distinct());
                    }
                    if (_info.Director.Count == 0)
                    {
                        _info.Director.AddRange(PageMeta.Meta(_movie, "video:director").Distinct());
                    }
                    if (_info.Genre.Count == 0)
                    {
                        // summary like "amerikai sci-fi, " -> genre after the nationality
                        string _summary = _m.Groups["s"].Value.Trim().TrimEnd(',').Trim();
                        int _space = _summary.IndexOf(' ');
                        if (_space > 0)
                        {
                            _info.Genre.AddRange(_summary.Substring(_space + 1).Split(',').Select(x => x.Trim()).Where(x => x.Length != 0));
                        }
                    }
                    // the first og:image is the poster; the rest are stills
                    string _poster = PageMeta.FirstMeta(_movie, "og:image") ?? _image;
                    if (!IsValidYear(_info.Year))
                    {
                        continue;
                    }
                    ResultMovieItem _item = new ResultMovieItem(_id, _info.Name, PageMeta.AbsoluteUrl(Host, _poster), CollectorName);
                    _item.MovieInfo = _info;
                    _item.CollectorMovieUrl = _url;
                    ResultsList.Add(_item);
                }
                catch (Exception ex)
                {
                    Loggy.Logger.DebugException("PORT.hu " + _id, ex);
                }
            }
            return ResultsList.Count != 0;
        }
    }
}

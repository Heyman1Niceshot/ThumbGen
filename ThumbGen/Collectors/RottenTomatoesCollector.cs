using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web;

namespace ThumbGen
{
    /// <summary>
    /// Rotten Tomatoes (no key). Search page + movie pages read through schema.org data:
    /// poster, genres, director, cast, certification, release date; the Tomatometer (0-100) becomes the
    /// 0-10 Rating; the synopsis comes from the page's synopsis block.
    /// </summary>
    [MovieCollector(BaseCollector.ROTTENTOMATOES)]
    internal class RottenTomatoesCollector : BaseCollector
    {
        private const int MaxResults = 6;

        public override Country Country
        {
            get { return Country.USA; }
        }

        public override string Host
        {
            get { return "https://www.rottentomatoes.com"; }
        }

        public override string CollectorName
        {
            get { return ROTTENTOMATOES; }
        }

        public override bool SupportsMovieInfo
        {
            get { return true; }
        }

        public override string Tooltip
        {
            get { return "Posters and info from Rotten Tomatoes; Rating = Tomatometer / 10."; }
        }

        public override bool GetResults(string keywords, string imdbID, bool skipImages)
        {
            if (string.IsNullOrEmpty(keywords))
            {
                return false;
            }
            string _page = Helpers.GetPage(string.Format("{0}/search?search={1}", Host, Uri.EscapeDataString(keywords)));
            if (string.IsNullOrEmpty(_page))
            {
                return false;
            }
            // movie results: <a href="https://www.rottentomatoes.com/m/matrix" class="unset" data-qa="info-name" slot="title">
            List<string> _links = Regex.Matches(_page, "<a href=\"(?<l>https://www\\.rottentomatoes\\.com/m/[^\"/]+)\"[^>]*data-qa=\"info-name\"", RegexOptions.IgnoreCase)
                .Cast<Match>().Select(m => m.Groups["l"].Value).Distinct().Take(MaxResults).ToList();

            foreach (string _url in _links)
            {
                if (FileManager.CancellationPending)
                {
                    break;
                }
                try
                {
                    string _movie = Helpers.GetPage(_url);
                    var _ld = PageMeta.FindJsonLd(_movie, "Movie");
                    if (_ld == null)
                    {
                        continue;
                    }
                    MovieInfo _info = new MovieInfo();
                    string _image = PageMeta.FillMovieInfo(_ld, _info);
                    // the schema description is a generic site text: use the real synopsis
                    Match _syn = Regex.Match(_movie, "data-qa=\"synopsis-value\">(?<s>.*?)</rt-text>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
                    _info.Overview = _syn.Success ? HttpUtility.HtmlDecode(Regex.Replace(_syn.Groups["s"].Value, "<[^>]+>", string.Empty)).Trim() : null;
                    Ratings.ReadRottenTomatoesScores(_movie, _info);
                    string _rating = _ld["contentRating"] != null ? _ld["contentRating"].ToString() : null;
                    if (!string.IsNullOrEmpty(_rating))
                    {
                        _info.Certification = _rating;
                    }
                    if (string.IsNullOrEmpty(_info.Name) || !IsValidYear(_info.Year))
                    {
                        continue;
                    }
                    ResultMovieItem _item = new ResultMovieItem(_url.Substring(_url.LastIndexOf('/') + 1), _info.Name, _image, CollectorName);
                    _item.MovieInfo = _info;
                    _item.CollectorMovieUrl = _url;
                    ResultsList.Add(_item);
                }
                catch (Exception ex)
                {
                    Loggy.Logger.DebugException("Rotten Tomatoes " + _url, ex);
                }
            }
            return ResultsList.Count != 0;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web;

namespace ThumbGen
{
    /// <summary>
    /// Filmposter-Archiv.de (German poster archive). Rewritten: the search result list already carries
    /// title, year and the poster path (thumbnails/1999/x.jpg -> full size filmplakat/1999/x.jpg),
    /// so no hidden browser window and no extra page downloads are needed any more.
    /// </summary>
    [MovieCollector(BaseCollector.FILMPOSTERARCHIV)]
    internal class FilmposterArchivCollector : BaseCollector
    {
        private const int MaxResults = 20;

        public override Country Country
        {
            get { return Country.Germany; }
        }

        public override string Host
        {
            get { return "https://www.filmposter-archiv.de"; }
        }

        public override string CollectorName
        {
            get { return FILMPOSTERARCHIV; }
        }

        public override bool GetResults(string keywords, string imdbID, bool skipImages)
        {
            if (string.IsNullOrEmpty(keywords))
            {
                return false;
            }
            Encoding _latin1 = Encoding.GetEncoding("iso-8859-1");
            string _page = Helpers.GetPage(string.Format("{0}/suche.php?&filmtitel={1}&productSearch=productSearch&sent=1",
                Host, HttpUtility.UrlEncode(keywords, _latin1)), _latin1);
            if (string.IsNullOrEmpty(_page))
            {
                return false;
            }
            // <a class="thumbnail" href="filmplakat.php?id=366" title="Filmplakat: Matrix" ...>Matrix (1999)<span><img src="thumbnails/1999/matrix_gr.jpg"
            MatchCollection _matches = Regex.Matches(_page,
                "<a class=\"thumbnail\" href=\"filmplakat\\.php\\?id=(?<id>\\d+)\" title=\"Filmplakat: (?<t>[^\"]+)\"[^>]*>[^<]*?\\((?<y>\\d{4})\\)<span><img src=\"thumbnails/(?<p>[^\"]+)\"",
                RegexOptions.IgnoreCase);

            foreach (Match _m in _matches.Cast<Match>().Take(MaxResults))
            {
                string _year = _m.Groups["y"].Value;
                if (!IsValidYear(_year))
                {
                    continue;
                }
                MovieInfo _info = new MovieInfo();
                _info.Name = HttpUtility.HtmlDecode(_m.Groups["t"].Value).Trim();
                _info.Year = _year;
                string _poster = string.Format("{0}/filmplakat/{1}", Host, _m.Groups["p"].Value);
                ResultMovieItem _item = new ResultMovieItem(_m.Groups["id"].Value, _info.Name, _poster, CollectorName);
                _item.MovieInfo = _info;
                _item.CollectorMovieUrl = string.Format("{0}/filmplakat.php?id={1}", Host, _m.Groups["id"].Value);
                ResultsList.Add(_item);
            }
            return ResultsList.Count != 0;
        }
    }
}

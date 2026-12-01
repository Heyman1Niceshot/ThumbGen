using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace ThumbGen
{
    /// <summary>
    /// Letterboxd (no key). Its search page blocks apps, but film pages can be opened by id
    /// (letterboxd.com/imdb/tt.../ or /tmdb/{id}/), so the movie is identified through TMDb first.
    /// Gives a large poster, plot, genres, director, cast and the Letterboxd rating (0-5 -> 0-10).
    /// </summary>
    [MovieCollector(BaseCollector.LETTERBOXD)]
    internal class LetterboxdCollector : KeyedCollectorBase
    {
        // reuses KeyedCollectorBase only for its TMDb id lookup: no key is needed
        protected override string KeyServiceId
        {
            get { return null; }
        }

        public override bool IsDead
        {
            get { return false; }
        }

        public override string DeadReason
        {
            get { return null; }
        }

        public override Country Country
        {
            get { return Country.International; }
        }

        public override string Host
        {
            get { return "https://letterboxd.com"; }
        }

        public override string CollectorName
        {
            get { return LETTERBOXD; }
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
            get { return "Large posters and info from Letterboxd (movie found through TheMovieDB)."; }
        }

        public override bool GetResults(string keywords, string imdbID, bool skipImages)
        {
            try
            {
                string[] _movie = ResolveMovie(keywords, imdbID);
                if (_movie == null)
                {
                    return false;
                }
                string _url = !string.IsNullOrEmpty(_movie[1])
                    ? string.Format("{0}/imdb/{1}/", Host, _movie[1])
                    : string.Format("{0}/tmdb/{1}/", Host, _movie[0]);
                string _page = Helpers.GetPage(_url);
                var _ld = PageMeta.FindJsonLd(_page, "Movie");
                if (_ld == null)
                {
                    return false;
                }
                MovieInfo _info = new MovieInfo();
                _info.IMDBID = _movie[1];
                string _image = PageMeta.FillMovieInfo(_ld, _info);
                // 0-600-0-900-crop -> larger 0-1000-0-1500-crop
                if (!string.IsNullOrEmpty(_image))
                {
                    _image = Regex.Replace(_image, "-0-\\d+-0-\\d+-crop", "-0-1000-0-1500-crop");
                }
                if (string.IsNullOrEmpty(_info.Name) || !IsValidYear(_info.Year))
                {
                    return false;
                }
                ResultMovieItem _item = new ResultMovieItem(_movie[0], _info.Name, _image, CollectorName);
                _item.MovieInfo = _info;
                _item.CollectorMovieUrl = _ld["@id"] != null ? _ld["@id"].ToString() : _url;
                ResultsList.Add(_item);
            }
            catch (Exception ex)
            {
                Loggy.Logger.DebugException("Letterboxd", ex);
            }
            return ResultsList.Count != 0;
        }
    }
}

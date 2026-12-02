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
    /// Shared plumbing for the JSON based TV collectors (TVmaze, TMDb TV):
    /// episode detection from the file name, JSON download, and adding posters/backdrops.
    /// Like TheTVDB, these only search when the current file looks like an episode (S01E01, 1x01...).
    /// </summary>
    internal abstract class TvJsonCollectorBase : BaseCollector
    {
        // how many shows from a name search are looked at
        protected const int MaxShows = 3;
        protected const int MaxPosters = 20;
        protected const int MaxBackdrops = 20;

        protected EpisodeData m_EpisodeData;

        public override Country Country
        {
            get { return Country.International; }
        }

        public override bool SupportsMovieInfo
        {
            get { return true; }
        }

        public override bool SupportsBackdrops
        {
            get { return true; }
        }

        public override bool SupportsIMDbSearch
        {
            get { return true; }
        }

        protected abstract bool SearchShows(string keywords, string imdbID, bool skipImages);

        public override bool GetResults(string keywords, string imdbID, bool skipImages)
        {
            m_EpisodeData = null;
            try
            {
                if (this.CurrentMovie != null)
                {
                    m_EpisodeData = EpisodeData.GetEpisodeData(this.CurrentMovie.Filename);
                }
            }
            catch { }

            // TV only: without a detected episode number there is nothing to look up
            if (m_EpisodeData == null || string.IsNullOrEmpty(m_EpisodeData.Episode))
            {
                return false;
            }

            try
            {
                return SearchShows(keywords, imdbID, skipImages);
            }
            catch (Exception ex)
            {
                Loggy.Logger.DebugException(CollectorName + " GetResults", ex);
                return ResultsList.Count != 0;
            }
        }

        protected int SeasonNumber
        {
            get
            {
                int _s;
                return m_EpisodeData != null && int.TryParse(m_EpisodeData.Season, out _s) ? _s : -1;
            }
        }

        protected int EpisodeNumber
        {
            get
            {
                int _e;
                return m_EpisodeData != null && int.TryParse(m_EpisodeData.Episode, out _e) ? _e : -1;
            }
        }

        protected static JToken GetJson(string url)
        {
            string _json = Helpers.GetPage(url);
            if (string.IsNullOrEmpty(_json))
            {
                return null;
            }
            try
            {
                return JToken.Parse(_json);
            }
            catch (Exception ex)
            {
                Loggy.Logger.DebugException("bad JSON from " + url, ex);
                return null;
            }
        }

        protected static string Str(JToken token, string path)
        {
            if (token == null)
            {
                return null;
            }
            JToken _t = token.SelectToken(path);
            return _t == null || _t.Type == JTokenType.Null ? null : _t.ToString();
        }

        protected static string StripHtml(string html)
        {
            return string.IsNullOrEmpty(html) ? html : HttpUtility.HtmlDecode(Regex.Replace(html, "<[^>]+>", string.Empty)).Trim();
        }

        protected static string YearOf(string date)
        {
            return !string.IsNullOrEmpty(date) && date.Length >= 4 ? date.Substring(0, 4) : null;
        }

        protected static string FormatDate(string date)
        {
            DateTimeFormatInfo _dtfi = new DateTimeFormatInfo();
            _dtfi.DateSeparator = "-";
            _dtfi.ShortDatePattern = "yyyy-MM-dd";
            return Helpers.GetFormattedDate(date, _dtfi);
        }

        protected void AddPoster(string showId, MovieInfo info, string imageUrl, int season, string showUrl)
        {
            if (string.IsNullOrEmpty(imageUrl) || info == null)
            {
                return;
            }
            ResultMovieItem _item = new ResultMovieItem(showId, info.Name, imageUrl, CollectorName);
            _item.MovieInfo = info;
            _item.CollectorMovieUrl = showUrl;
            if (season >= 0)
            {
                _item.Season = season;
                _item.IsSeasonCover = true;
                _item.ExtraText = string.Format(" [Season {0}]", season);
            }
            ResultsList.Add(_item);
        }

        protected void AddBackdrop(string showId, string imdbId, string thumbUrl, string originalUrl, string width, string height, bool isBanner)
        {
            if (string.IsNullOrEmpty(originalUrl))
            {
                return;
            }
            BackdropItem _bi = new BackdropItem(showId, imdbId, CollectorName, string.IsNullOrEmpty(thumbUrl) ? originalUrl : thumbUrl, originalUrl);
            if (m_EpisodeData != null)
            {
                _bi.Season = m_EpisodeData.Season;
                _bi.Episode = m_EpisodeData.Episode;
            }
            _bi.IsBanner = isBanner;
            _bi.SetSize(width, height);
            BackdropsList.Add(_bi);
        }

        /// <summary>Fills the season's episode list and the current episode's details.</summary>
        protected void SetEpisodes(MovieInfo info, IEnumerable<EpisodeInfo> seasonEpisodes)
        {
            if (info == null || seasonEpisodes == null)
            {
                return;
            }
            foreach (EpisodeInfo _ep in seasonEpisodes.OrderBy(x => x.Number))
            {
                info.Episodes.Add(_ep.Number.ToString(CultureInfo.InvariantCulture));
                info.EpisodesNames.Add(_ep.Name ?? string.Empty);
                if (_ep.Number == EpisodeNumber)
                {
                    info.Season = m_EpisodeData.Season;
                    info.Episode = _ep.Number.ToString(CultureInfo.InvariantCulture);
                    info.EpisodeName = _ep.Name;
                    info.EpisodePlot = _ep.Plot;
                    if (!string.IsNullOrEmpty(_ep.AirDate))
                    {
                        try
                        {
                            info.SetEpisodeReleaseDate(FormatDate(_ep.AirDate));
                        }
                        catch { }
                    }
                    if (_ep.Directors != null && _ep.Directors.Count != 0)
                    {
                        info.Director = _ep.Directors;
                    }
                    if (_ep.Writers != null && _ep.Writers.Count != 0)
                    {
                        info.Writers = _ep.Writers;
                    }
                    if (_ep.GuestStars != null && _ep.GuestStars.Count != 0)
                    {
                        info.GuestStars = _ep.GuestStars;
                    }
                }
            }
        }

        protected class EpisodeInfo
        {
            public int Number;
            public string Name;
            public string Plot;
            public string AirDate;
            public List<string> Directors;
            public List<string> Writers;
            public List<string> GuestStars;
        }
    }
}

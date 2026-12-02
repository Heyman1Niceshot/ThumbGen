using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ThumbGen
{
    /// <summary>
    /// AniList (GraphQL, https://graphql.anilist.co): free, no API key. Anime movies and series:
    /// title, year, plot, genres, score, studio, cover image and banner (as backdrop).
    /// </summary>
    [MovieCollector(BaseCollector.ANILIST)]
    internal class AniListCollector : BaseCollector
    {
        private const string Api = "https://graphql.anilist.co";
        private const int MaxResults = 8;

        private const string SearchQuery =
            "query($s:String){Page(perPage:" + "8" + "){media(search:$s,type:ANIME,sort:SEARCH_MATCH){" +
            "id title{romaji english native} format seasonYear startDate{year month day} description(asHtml:false) " +
            "genres averageScore duration episodes studios(isMain:true){nodes{name}} coverImage{extraLarge large} " +
            "bannerImage siteUrl countryOfOrigin}}}";

        public override string CollectorName
        {
            get { return ANILIST; }
        }

        public override string Host
        {
            get { return "https://graphql.anilist.co"; }
        }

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

        public override string Tooltip
        {
            get { return "Anime movies and series. Free, no API key."; }
        }

        private static JToken Post(string query, object variables)
        {
            try
            {
                using (TimeoutWebClient _client = new TimeoutWebClient())
                {
                    _client.Encoding = Encoding.UTF8;
                    _client.Headers[HttpRequestHeader.ContentType] = "application/json";
                    _client.Headers[HttpRequestHeader.Accept] = "application/json";
                    string _body = JsonConvert.SerializeObject(new { query = query, variables = variables });
                    return JToken.Parse(_client.UploadString(Api, "POST", _body));
                }
            }
            catch (WebException ex)
            {
                if (ex.Response != null)
                {
                    ex.Response.Close();
                }
                Loggy.Logger.DebugException("AniList request", ex);
                return null;
            }
            catch (Exception ex)
            {
                Loggy.Logger.DebugException("AniList request", ex);
                return null;
            }
        }

        private static string Str(JToken token, string path)
        {
            if (token == null)
            {
                return null;
            }
            JToken _t = token.SelectToken(path);
            return _t == null || _t.Type == JTokenType.Null ? null : _t.ToString();
        }

        public override bool GetResults(string keywords, string imdbID, bool skipImages)
        {
            if (string.IsNullOrEmpty(keywords))
            {
                return false;
            }
            JToken _data = Post(SearchQuery, new { s = keywords });
            JArray _media = _data != null ? _data.SelectToken("data.Page.media") as JArray : null;
            if (_media == null)
            {
                return false;
            }

            foreach (JToken _m in _media.Take(MaxResults))
            {
                if (FileManager.CancellationPending)
                {
                    break;
                }
                string _id = Str(_m, "id");
                MovieInfo _info = new MovieInfo();
                _info.Name = Str(_m, "title.english") ?? Str(_m, "title.romaji");
                _info.OriginalTitle = Str(_m, "title.romaji") ?? _info.Name;
                _info.Year = Str(_m, "seasonYear") ?? Str(_m, "startDate.year");
                if (string.IsNullOrEmpty(_info.Name) || !IsValidYear(_info.Year))
                {
                    continue;
                }
                string _plot = Str(_m, "description");
                _info.Overview = string.IsNullOrEmpty(_plot) ? null : HttpUtility.HtmlDecode(Regex.Replace(_plot, "<[^>]+>", string.Empty)).Trim();
                string _score = Str(_m, "averageScore");
                int _s;
                if (int.TryParse(_score, out _s) && _s > 0)
                {
                    _info.Rating = (_s / 10.0).ToString("0.#", CultureInfo.InvariantCulture); // 0-100 -> 0-10
                }
                _info.Runtime = Str(_m, "duration");
                JArray _genres = _m.SelectToken("genres") as JArray;
                if (_genres != null)
                {
                    _info.Genre.AddRange(_genres.Select(x => x.ToString()));
                }
                JArray _studios = _m.SelectToken("studios.nodes") as JArray;
                if (_studios != null)
                {
                    _info.Studios.AddRange(_studios.Select(x => Str(x, "name")).Where(x => !string.IsNullOrEmpty(x)));
                }
                string _y = Str(_m, "startDate.year"), _mo = Str(_m, "startDate.month"), _d = Str(_m, "startDate.day");
                if (!string.IsNullOrEmpty(_y) && !string.IsNullOrEmpty(_mo) && !string.IsNullOrEmpty(_d))
                {
                    try
                    {
                        _info.SetReleaseDate(new DateTime(int.Parse(_y), int.Parse(_mo), int.Parse(_d)).ToString(FileManager.Configuration.Options.CustomDateFormat));
                    }
                    catch { }
                }

                string _cover = Str(_m, "coverImage.extraLarge") ?? Str(_m, "coverImage.large");
                if (!string.IsNullOrEmpty(_cover))
                {
                    ResultMovieItem _item = new ResultMovieItem(_id, _info.Name, _cover, CollectorName);
                    _item.MovieInfo = _info;
                    _item.CollectorMovieUrl = Str(_m, "siteUrl");
                    ResultsList.Add(_item);
                }
                string _banner = Str(_m, "bannerImage");
                if (!skipImages && !string.IsNullOrEmpty(_banner))
                {
                    BackdropItem _bi = new BackdropItem(_id, null, CollectorName, _banner, _banner);
                    _bi.IsBanner = true;
                    _bi.SetSize("1900", "400");
                    BackdropsList.Add(_bi);
                }
            }
            return ResultsList.Count != 0;
        }
    }
}

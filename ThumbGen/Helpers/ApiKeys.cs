using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Xml.Linq;

namespace ThumbGen
{
    /// <summary>One external service that needs a (free) personal API key.</summary>
    public class ApiKeyService
    {
        public string Id { get; set; }              // storage key, e.g. "fanarttv"
        public string Name { get; set; }            // display name
        public string WhatItAdds { get; set; }      // one line
        public string SignUpUrl { get; set; }       // where to get the key
        public string[] Steps { get; set; }         // numbered steps for non-technical users
        public string CollectorName { get; set; }   // collector that uses the key
        public string CopyHelper { get; set; }      // extra value the steps ask the user to paste somewhere (shown with a Copy button)

        /// <summary>URL of a real lookup with the key; {0} = key.</summary>
        public string TestUrlFormat { get; set; }

        /// <summary>Extra request headers for the test call; values may contain {0} = key.</summary>
        public Dictionary<string, string> TestHeaders { get; set; }

        /// <summary>Decides from a successful response body whether the key works (null = any 200 is fine).</summary>
        public Func<string, bool> IsValidResponse { get; set; }
    }

    /// <summary>
    /// Personal API keys, stored next to ThumbGen.exe in ApiKeys.xml (shared by all profiles,
    /// never in the source code or the repository).
    /// </summary>
    public static class ApiKeys
    {
        public const string FanartTv = "fanarttv";
        public const string Omdb = "omdb";
        public const string MdbList = "mdblist";
        public const string Trakt = "trakt";
        public const string Simkl = "simkl";

        public static readonly List<ApiKeyService> Services = new List<ApiKeyService>
        {
            new ApiKeyService
            {
                Id = FanartTv,
                Name = "fanart.tv",
                CollectorName = BaseCollector.FANARTTV,
                WhatItAdds = "High quality posters, backgrounds, logos and disc art for movies and TV shows.",
                SignUpUrl = "https://fanart.tv/get-an-api-key/",
                Steps = new[]
                {
                    "Click \"Open\" above (or \"Copy link\" and paste it into your browser).",
                    "Create a free fanart.tv account and log in.",
                    "On the API page, copy your \"Personal API Key\".",
                    "Come back here, click \"Paste\", then \"Test key\"."
                },
                TestUrlFormat = "https://webservice.fanart.tv/v3/movies/603?api_key={0}"
            },
            new ApiKeyService
            {
                Id = Omdb,
                Name = "OMDb",
                CollectorName = BaseCollector.OMDB,
                WhatItAdds = "Movie info from IMDb: plot, cast, IMDb rating, Metascore, poster.",
                SignUpUrl = "https://www.omdbapi.com/apikey.aspx",
                Steps = new[]
                {
                    "Click \"Open\" above (or \"Copy link\" and paste it into your browser).",
                    "Choose \"FREE! (1,000 daily limit)\", enter your e-mail and submit.",
                    "Open the e-mail from OMDb and click the activation link in it.",
                    "Copy the key from that e-mail, come back here, click \"Paste\", then \"Test key\"."
                },
                TestUrlFormat = "https://www.omdbapi.com/?i=tt0133093&apikey={0}",
                IsValidResponse = body => body != null && body.Contains("\"Response\":\"True\"")
            },
            new ApiKeyService
            {
                Id = MdbList,
                Name = "MDBList",
                CollectorName = BaseCollector.MDBLIST,
                WhatItAdds = "Ratings from many sites at once: IMDb, Rotten Tomatoes, Metacritic, Letterboxd, Trakt.",
                SignUpUrl = "https://mdblist.com/preferences/",
                Steps = new[]
                {
                    "Click \"Open\" above (or \"Copy link\" and paste it into your browser).",
                    "Log in to MDBList (free, e.g. with a Trakt or Google account).",
                    "On the Preferences page, find \"API Access\" and copy your API key (create one if there is none).",
                    "Come back here, click \"Paste\", then \"Test key\"."
                },
                TestUrlFormat = "https://api.mdblist.com/imdb/movie/tt0133093?apikey={0}"
            },
            new ApiKeyService
            {
                Id = Trakt,
                Name = "Trakt",
                CollectorName = BaseCollector.TRAKT,
                WhatItAdds = "Movie and TV info plus the Trakt community rating.",
                SignUpUrl = "https://trakt.tv/oauth/applications/new",
                Steps = new[]
                {
                    "Click \"Open\" above (or \"Copy link\" and paste it into your browser) and log in to Trakt (free).",
                    "Name: type ThumbGen. Redirect uri: paste urn:ietf:wg:oauth:2.0:oob (click \"Copy\" next to this line).",
                    "Click \"Save App\", then copy the \"Client ID\" shown on the next page.",
                    "Come back here, click \"Paste\", then \"Test key\"."
                },
                CopyHelper = "urn:ietf:wg:oauth:2.0:oob",
                TestUrlFormat = "https://api.trakt.tv/movies/tt0133093?dummy={0}",
                TestHeaders = new Dictionary<string, string> { { "trakt-api-version", "2" }, { "trakt-api-key", "{0}" }, { "Content-Type", "application/json" } }
            },
            new ApiKeyService
            {
                Id = Simkl,
                Name = "Simkl",
                CollectorName = BaseCollector.SIMKL,
                WhatItAdds = "Movie, TV and anime info with posters and fanart.",
                SignUpUrl = "https://simkl.com/settings/developer/new/",
                Steps = new[]
                {
                    "Click \"Open\" above (or \"Copy link\" and paste it into your browser) and log in to Simkl (free).",
                    "Name: type ThumbGen. Redirect URI: paste urn:ietf:wg:oauth:2.0:oob (click \"Copy\" next to this line).",
                    "Save, then copy the \"Client ID\" of the new app.",
                    "Come back here, click \"Paste\", then \"Test key\"."
                },
                CopyHelper = "urn:ietf:wg:oauth:2.0:oob",
                TestUrlFormat = "https://api.simkl.com/search/movie?q=matrix&client_id={0}"
            },
        };

        private static Dictionary<string, string> s_Keys;

        public static string FilePath
        {
            get
            {
                Assembly _entry = Assembly.GetEntryAssembly();
                string _dir = _entry != null ? Path.GetDirectoryName(_entry.Location) : AppDomain.CurrentDomain.BaseDirectory;
                return Path.Combine(_dir, "ApiKeys.xml");
            }
        }

        private static Dictionary<string, string> Keys
        {
            get
            {
                if (s_Keys == null)
                {
                    s_Keys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    try
                    {
                        if (File.Exists(FilePath))
                        {
                            foreach (XElement _e in XDocument.Load(FilePath).Root.Elements("key"))
                            {
                                XAttribute _id = _e.Attribute("service");
                                if (_id != null && !string.IsNullOrEmpty(_e.Value))
                                {
                                    s_Keys[_id.Value] = _e.Value.Trim();
                                }
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        Loggy.Logger.DebugException("Cannot read ApiKeys.xml", ex);
                    }
                }
                return s_Keys;
            }
        }

        public static string Get(string serviceId)
        {
            string _k;
            return Keys.TryGetValue(serviceId, out _k) ? _k : null;
        }

        public static bool Has(string serviceId)
        {
            return !string.IsNullOrEmpty(Get(serviceId));
        }

        /// <summary>Trims spaces, quotes and line breaks that come along when copying from web pages or e-mails.</summary>
        public static string Clean(string key)
        {
            return string.IsNullOrEmpty(key) ? string.Empty : key.Trim().Trim('"', '\'', '<', '>').Replace("\r", "").Replace("\n", "").Replace(" ", "");
        }

        public static void SetAll(IDictionary<string, string> values)
        {
            foreach (KeyValuePair<string, string> _p in values)
            {
                string _v = Clean(_p.Value);
                if (string.IsNullOrEmpty(_v))
                {
                    Keys.Remove(_p.Key);
                }
                else
                {
                    Keys[_p.Key] = _v;
                }
            }
            try
            {
                new XDocument(new XElement("apikeys",
                    Keys.Select(x => new XElement("key", new XAttribute("service", x.Key), x.Value)))).Save(FilePath);
            }
            catch (Exception ex)
            {
                Loggy.Logger.ErrorException("Cannot save ApiKeys.xml", ex);
                throw;
            }
        }

        public static ApiKeyService GetService(string serviceId)
        {
            return Services.FirstOrDefault(x => string.Equals(x.Id, serviceId, StringComparison.OrdinalIgnoreCase));
        }

        public static ApiKeyService GetServiceForCollector(string collectorName)
        {
            return Services.FirstOrDefault(x => string.Equals(x.CollectorName, collectorName, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Does a real lookup with the key. Returns null when it works, else a short reason.</summary>
        public static string Test(ApiKeyService service, string key)
        {
            key = Clean(key);
            if (string.IsNullOrEmpty(key))
            {
                return "No key entered.";
            }
            try
            {
                using (TimeoutWebClient _c = new TimeoutWebClient())
                {
                    _c.Headers[HttpRequestHeader.Accept] = "application/json";
                    if (service.TestHeaders != null)
                    {
                        foreach (KeyValuePair<string, string> _h in service.TestHeaders)
                        {
                            _c.Headers[_h.Key] = string.Format(_h.Value, key);
                        }
                    }
                    string _body = _c.DownloadString(string.Format(service.TestUrlFormat, Uri.EscapeDataString(key)));
                    if (service.IsValidResponse != null && !service.IsValidResponse(_body))
                    {
                        return "The service did not accept the key: " + (_body.Length > 200 ? _body.Substring(0, 200) : _body);
                    }
                    return null;
                }
            }
            catch (WebException ex)
            {
                HttpWebResponse _r = ex.Response as HttpWebResponse;
                string _reason = ex.Message;
                if (_r != null)
                {
                    int _code = (int)_r.StatusCode;
                    _reason = (_code == 401 || _code == 403)
                        ? string.Format("The key was rejected (HTTP {0}). Check that you copied the whole key and that it is activated.", _code)
                        : string.Format("The service answered HTTP {0} ({1}).", _code, _r.StatusDescription);
                    _r.Close();
                }
                return _reason;
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }
    }
}

using System;
using System.Net;

namespace ThumbGen
{
    /// <summary>
    /// Central place for network defaults. Old defaults (TLS 1.0, 2 connections per host,
    /// 100 s timeouts, no compression) made most collectors either fail or stall.
    /// </summary>
    public static class WebDefaults
    {
        public const int TimeoutMs = 15000;

        public const string UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

        private static bool s_Initialized;

        public static void Initialize()
        {
            if (s_Initialized)
            {
                return;
            }
            s_Initialized = true;

            try
            {
                // Tls13 = 12288 (not named in the 4.8 enum on every machine)
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)12288;
            }
            catch (NotSupportedException)
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            }
            ServicePointManager.DefaultConnectionLimit = 16;
            ServicePointManager.Expect100Continue = false;
        }

        /// <summary>Applies timeouts, decompression and a modern User-Agent to a request.</summary>
        public static void Apply(WebRequest request)
        {
            if (request == null)
            {
                return;
            }
            request.Timeout = TimeoutMs;
            HttpWebRequest _http = request as HttpWebRequest;
            if (_http != null)
            {
                _http.ReadWriteTimeout = TimeoutMs;
                _http.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                if (string.IsNullOrEmpty(_http.UserAgent))
                {
                    _http.UserAgent = UserAgent;
                }
                // some sites (e.g. blu-ray.com) answer "error42" to requests without browser-like headers
                if (string.IsNullOrEmpty(_http.Accept))
                {
                    _http.Accept = "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8";
                }
                if (string.IsNullOrEmpty(_http.Headers[HttpRequestHeader.AcceptLanguage]))
                {
                    _http.Headers[HttpRequestHeader.AcceptLanguage] = "en-US,en;q=0.9";
                }
            }
        }
    }

    /// <summary>
    /// WebClient with a 15 s timeout, gzip/deflate and a modern User-Agent (unless the caller sets one).
    /// </summary>
    public class TimeoutWebClient : WebClient
    {
        public int Timeout { get; set; }

        public TimeoutWebClient()
        {
            Timeout = WebDefaults.TimeoutMs;
        }

        protected override WebRequest GetWebRequest(Uri address)
        {
            WebRequest _req = base.GetWebRequest(address);
            if (_req != null)
            {
                // Apply() only fills the User-Agent when the caller did not set one
                WebDefaults.Apply(_req);
                _req.Timeout = Timeout;
                HttpWebRequest _http = _req as HttpWebRequest;
                if (_http != null)
                {
                    _http.ReadWriteTimeout = Timeout;
                }
            }
            return _req;
        }
    }
}

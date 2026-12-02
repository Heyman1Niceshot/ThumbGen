using System;
using System.IO;
using System.Net;

namespace ThumbGen
{
    /// <summary>
    /// Reads an image's pixel size from the first bytes of the file (JPEG SOFn, PNG IHDR, WebP VP8/VP8L/VP8X)
    /// without downloading the whole image: asks for the first 64 KB (HTTP Range) and stops reading as soon
    /// as the size is known.
    /// </summary>
    public static class ImageHeader
    {
        private const int MaxBytes = 65536;

        /// <summary>Returns {width, height} or null.</summary>
        public static int[] GetSize(string url)
        {
            if (string.IsNullOrEmpty(url))
            {
                return null;
            }
            try
            {
                HttpWebRequest _req = WebRequest.Create(url) as HttpWebRequest;
                if (_req == null)
                {
                    return null;
                }
                WebDefaults.Apply(_req);
                _req.Accept = "image/*,*/*;q=0.8";
                _req.AddRange(0, MaxBytes - 1);
                using (WebResponse _resp = _req.GetResponse())
                using (Stream _s = _resp.GetResponseStream())
                {
                    byte[] _buf = new byte[MaxBytes];
                    int _len = 0, _n;
                    int[] _size = null;
                    // read in chunks until the size can be parsed (servers that ignore Range send the
                    // whole file; we simply stop early)
                    while (_len < MaxBytes && (_n = _s.Read(_buf, _len, Math.Min(8192, MaxBytes - _len))) > 0)
                    {
                        _len += _n;
                        _size = Parse(_buf, _len);
                        if (_size != null)
                        {
                            break;
                        }
                    }
                    return _size;
                }
            }
            catch (WebException ex)
            {
                if (ex.Response != null)
                {
                    ex.Response.Close();
                }
                return null;
            }
            catch
            {
                return null;
            }
        }

        private static int BE16(byte[] b, int i) { return (b[i] << 8) | b[i + 1]; }
        private static int LE16(byte[] b, int i) { return b[i] | (b[i + 1] << 8); }
        private static int LE24(byte[] b, int i) { return b[i] | (b[i + 1] << 8) | (b[i + 2] << 16); }
        private static int BE32(byte[] b, int i) { return (b[i] << 24) | (b[i + 1] << 16) | (b[i + 2] << 8) | b[i + 3]; }

        /// <summary>Parses the size from the bytes read so far, or null if not (yet) possible.</summary>
        public static int[] Parse(byte[] b, int len)
        {
            // PNG: 8 byte signature, IHDR width/height at 16/20
            if (len >= 24 && b[0] == 0x89 && b[1] == 'P' && b[2] == 'N' && b[3] == 'G')
            {
                return new[] { BE32(b, 16), BE32(b, 20) };
            }
            // WebP: RIFF....WEBP + chunk
            if (len >= 30 && b[0] == 'R' && b[1] == 'I' && b[2] == 'F' && b[3] == 'F' && b[8] == 'W' && b[9] == 'E' && b[10] == 'B' && b[11] == 'P')
            {
                if (b[12] == 'V' && b[13] == 'P' && b[14] == '8' && b[15] == ' ')   // lossy
                {
                    return new[] { LE16(b, 26) & 0x3FFF, LE16(b, 28) & 0x3FFF };
                }
                if (b[12] == 'V' && b[13] == 'P' && b[14] == '8' && b[15] == 'L')   // lossless
                {
                    int _bits = b[21] | (b[22] << 8) | (b[23] << 16) | (b[24] << 24);
                    return new[] { (_bits & 0x3FFF) + 1, ((_bits >> 14) & 0x3FFF) + 1 };
                }
                if (b[12] == 'V' && b[13] == 'P' && b[14] == '8' && b[15] == 'X')   // extended
                {
                    return new[] { LE24(b, 24) + 1, LE24(b, 27) + 1 };
                }
                return null;
            }
            // JPEG: walk the markers up to a SOFn
            if (len >= 4 && b[0] == 0xFF && b[1] == 0xD8)
            {
                int i = 2;
                while (i + 9 < len)
                {
                    if (b[i] != 0xFF)
                    {
                        return null;
                    }
                    byte _marker = b[i + 1];
                    if (_marker == 0xFF)
                    {
                        i++;
                        continue;
                    }
                    int _segLen = BE16(b, i + 2);
                    bool _isSof = _marker >= 0xC0 && _marker <= 0xCF && _marker != 0xC4 && _marker != 0xC8 && _marker != 0xCC;
                    if (_isSof)
                    {
                        return new[] { BE16(b, i + 7), BE16(b, i + 5) };
                    }
                    i += 2 + _segLen;
                }
            }
            return null;
        }
    }
}

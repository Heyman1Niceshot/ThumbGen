using System;
using System.IO;
using System.Windows.Media.Imaging;

namespace ThumbGen
{
    /// <summary>
    /// WebP support. ThumbGen's GDI+ code and ThumbGen.Renderer cannot read WebP, so any WebP image is
    /// turned into a full resolution JPEG (quality 95) the moment its bytes are loaded; everything after
    /// that (previews, choosing, saving, movie sheets) only ever sees JPEG.
    /// Decoding uses the Windows imaging component (WIC) WebP codec, which ships with Windows 10/11
    /// ("Webp Image Extensions").
    /// </summary>
    public static class ImageConvert
    {
        public const int JpegQuality = 95;

        /// <summary>True for the WebP signature: "RIFF" ???? "WEBP".</summary>
        public static bool IsWebP(byte[] data)
        {
            return data != null && data.Length >= 12 &&
                   data[0] == 'R' && data[1] == 'I' && data[2] == 'F' && data[3] == 'F' &&
                   data[8] == 'W' && data[9] == 'E' && data[10] == 'B' && data[11] == 'P';
        }

        /// <summary>Returns JPEG bytes for WebP input, the input unchanged otherwise (or if it cannot be converted).</summary>
        public static byte[] WebPToJpegIfNeeded(byte[] data)
        {
            if (!IsWebP(data))
            {
                return data;
            }
            try
            {
                using (MemoryStream _in = new MemoryStream(data))
                using (MemoryStream _out = new MemoryStream())
                {
                    BitmapDecoder _dec = BitmapDecoder.Create(_in, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                    BitmapSource _frame = _dec.Frames[0];
                    // JPEG has no alpha: flatten onto opaque 24 bit
                    BitmapSource _rgb = new FormatConvertedBitmap(_frame, System.Windows.Media.PixelFormats.Bgr24, null, 0);
                    JpegBitmapEncoder _enc = new JpegBitmapEncoder { QualityLevel = JpegQuality };
                    _enc.Frames.Add(BitmapFrame.Create(_rgb));
                    _enc.Save(_out);
                    Loggy.Logger.Debug("WebP image converted to JPEG ({0}x{1}, {2} -> {3} bytes)", _frame.PixelWidth, _frame.PixelHeight, data.Length, _out.Length);
                    return _out.ToArray();
                }
            }
            catch (Exception ex)
            {
                // no WebP codec on this PC (Windows "Webp Image Extensions" missing)
                Loggy.Logger.DebugException("Cannot convert WebP image (is the Windows WebP codec installed?)", ex);
                return data;
            }
        }
    }
}

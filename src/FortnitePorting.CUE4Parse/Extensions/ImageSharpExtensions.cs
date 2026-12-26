using CUE4Parse_Conversion.Textures;
using CUE4Parse.UE4.Assets.Exports.Texture;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SkiaSharp;

namespace FortnitePorting.CUE4Parse.Extensions;

public static class ImageSharpExtensions
{
    extension(UTexture texture)
    {
        public Image<Rgba32>? DecodeImageSharp()
        {
            if (texture is UVirtualTexture2D)
            {
                throw new NotSupportedException("Virtual textures cannot be exported as .tga at this time.");
            }

            var mip = texture.GetFirstMip();
            if (mip is null) return null;

            using var bitmap = texture.Decode()?.ToSkBitmap();
            if (bitmap is null) return null;

            using Image returnImage = bitmap.ColorType switch
            {
                SKColorType.Rgba8888 => Image.LoadPixelData<Rgba32>(bitmap.GetPixelSpan(), mip.SizeX, mip.SizeY),
                SKColorType.Bgra8888 => Image.LoadPixelData<Bgra32>(bitmap.GetPixelSpan(), mip.SizeX, mip.SizeY),
                SKColorType.Rgb888x => Image.LoadPixelData<Rgb24>(bitmap.GetPixelSpan(), mip.SizeX, mip.SizeY),
                SKColorType.Gray8 => Image.LoadPixelData<L8>(bitmap.GetPixelSpan(), mip.SizeX, mip.SizeY),
            };

            return returnImage.CloneAs<Rgba32>();
        }
    }
}

using ImageMagick;

namespace SharedKernel.ImageIntake.Tests.Component;

/// <summary>Builds encoded test images for the intake tests.</summary>
internal static class UploadImages
{
    /// <summary>Encodes a blue image in a format.</summary>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="format">The format.</param>
    /// <returns>The encoded bytes.</returns>
    public static byte[] Create(uint width, uint height, MagickFormat format)
    {
        using var image = new MagickImage(MagickColors.Blue, width, height);
        image.Format = format;
        return image.ToByteArray();
    }

    /// <summary>Opens a 16 by 16 pixel PNG as an upload stream.</summary>
    /// <returns>The stream, which the caller disposes.</returns>
    public static MemoryStream SmallPngUpload() => new(Create(16, 16, MagickFormat.Png));

    /// <summary>Encodes a JPEG that carries a profile that the sanitizer removes.</summary>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <returns>The encoded bytes.</returns>
    public static byte[] CreateJpegWithProfile(uint width, uint height)
    {
        using var image = new MagickImage(MagickColors.Blue, width, height);
        image.Format = MagickFormat.Jpeg;
        image.SetProfile(new ImageProfile("exif", new byte[] { 0x45, 0x78, 0x69, 0x66, 0, 0, 1, 2, 3, 4 }));
        return image.ToByteArray();
    }

    /// <summary>Encodes an animated WebP of two frames.</summary>
    /// <returns>The encoded bytes.</returns>
    public static byte[] CreateAnimatedWebP()
    {
        using var frames = new MagickImageCollection();
        frames.Add(new MagickImage(MagickColors.Red, 16, 16) { AnimationDelay = 10 });
        frames.Add(new MagickImage(MagickColors.Blue, 16, 16) { AnimationDelay = 10 });
        return frames.ToByteArray(MagickFormat.WebP);
    }
}

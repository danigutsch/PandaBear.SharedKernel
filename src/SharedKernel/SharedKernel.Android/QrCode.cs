using System.Globalization;
using System.Text;

namespace SharedKernel.Android;

/// <summary>A QR code (ISO/IEC 18004) of bytes with error correction level M, in the smallest of the versions 1 to 40 that holds them.</summary>
internal sealed class QrCode
{
    /// <summary>The most bytes that version 40 holds.</summary>
    public const int MaxBytes = 2331;

    private const int QuietZone = 4;

    private readonly QrModules _modules;

    private QrCode(QrModules modules, int version, int mask)
    {
        _modules = modules;
        Version = version;
        Mask = mask;
    }

    /// <summary>Gets the version, from 1 to 40.</summary>
    public int Version { get; }

    /// <summary>Gets the number of modules in a row, without the quiet zone.</summary>
    public int Size => _modules.Size;

    /// <summary>Gets the number of the mask pattern, from 0 to 7.</summary>
    internal int Mask { get; }

    /// <summary>Encodes bytes. Text needs ASCII or UTF-8, which readers recognize.</summary>
    /// <param name="content">The bytes.</param>
    /// <exception cref="ArgumentException"><paramref name="content"/> is empty or longer than <see cref="MaxBytes"/>.</exception>
    public static QrCode Encode(ReadOnlySpan<byte> content)
    {
        if (content.Length is 0 or > MaxBytes)
        {
            throw new ArgumentException("A QR code needs 1 to 2331 bytes.", nameof(content));
        }

        var version = QrVersion.Smallest(content.Length);
        QrModules modules = new(version);
        modules.PlaceData(QrCodewords.Create(content, version));
        var mask = Enumerable.Range(0, QrMask.Count).MinBy(candidate => QrMask.Penalty(modules.WithMask(candidate)));
        return new QrCode(modules.WithMask(mask), version.Number, mask);
    }

    /// <summary>Reports whether a module is dark.</summary>
    /// <param name="row">The row, from the top.</param>
    /// <param name="column">The column, from the left.</param>
    /// <exception cref="ArgumentOutOfRangeException">The position is outside the code.</exception>
    public bool IsDark(int row, int column)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, Size);
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, Size);
        return _modules[row, column];
    }

    /// <summary>Draws the code in black on white, with the quiet zone of four modules that a reader needs.</summary>
    /// <param name="moduleSize">The width of a module in pixels.</param>
    /// <returns>An SVG image.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="moduleSize"/> is not from 1 to 100.</exception>
    public string ToSvg(int moduleSize)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(moduleSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(moduleSize, 100);
        var width = Size + (2 * QuietZone);
        StringBuilder svg = new();
        svg.Append(CultureInfo.InvariantCulture, $"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {width} {width}\" shape-rendering=\"crispEdges\" width=\"{width * moduleSize}\" height=\"{width * moduleSize}\">\n");
        svg.Append(CultureInfo.InvariantCulture, $"<rect x=\"0\" y=\"0\" width=\"{width}\" height=\"{width}\" fill=\"#FFF\"/>\n");
        svg.Append("<path fill=\"#000\" d=\"");
        for (var row = 0; row < Size; row++)
        {
            AppendRow(svg, row);
        }

        return svg.Append("\"/>\n</svg>").ToString();
    }

    /// <summary>Draws one bar for each run of dark modules.</summary>
    private void AppendRow(StringBuilder svg, int row)
    {
        var start = 0;
        while (start < Size)
        {
            var end = start;
            while (end < Size && _modules[row, end])
            {
                end++;
            }

            if (end > start)
            {
                svg.Append(CultureInfo.InvariantCulture, $"M{start + QuietZone} {row + QuietZone}h{end - start}v1h-{end - start}z");
            }

            start = end + 1;
        }
    }
}

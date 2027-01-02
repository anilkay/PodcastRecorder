using SkiaSharp;

namespace PodcastRecorder.Video;

internal enum TextAlign
{
    Left,
    Center,
}

/// <summary>Draws text that wraps and shrinks until it fits its box. Laid out once, drawn every frame.</summary>
internal sealed class TextPainter : IDisposable
{
    private static readonly string[] Families = ["Segoe UI", "Helvetica Neue", "Inter", "Noto Sans", "DejaVu Sans", "Liberation Sans", "Arial"];

    private readonly SKTypeface _regular = Find(SKFontStyle.Normal);
    private readonly SKTypeface _bold = Find(SKFontStyle.Bold);
    private readonly Dictionary<(string Text, float Width, float Height, float Size, bool Bold, int Lines), Layout> _layouts = [];
    private readonly SKPaint _paint = new() { IsAntialias = true };

    public sealed record Layout(SKFont Font, IReadOnlyList<string> Lines, float LineHeight, float Width)
    {
        public float Height => Lines.Count * LineHeight;
    }

    public Layout Fit(string text, float width, float height, float size, bool bold, int maxLines = 8)
    {
        var key = (text, width, height, size, bold, maxLines);
        if (_layouts.TryGetValue(key, out var known)) return known;
        var face = FaceFor(text, bold);
        for (float s = size; ; s *= 0.92f)
        {
            var font = new SKFont(face, s) { Edging = SKFontEdging.Antialias, Subpixel = true };
            var lines = Wrap(text, font, width);
            bool last = s < size * 0.35f;
            if (!last && (lines.Count > maxLines || lines.Count * s * 1.25f > height || lines.Any(l => font.MeasureText(l) > width)))
            {
                font.Dispose();
                continue;
            }

            if (lines.Count > maxLines) lines = lines[..maxLines];
            return _layouts[key] = new Layout(font, lines, s * 1.25f, lines.Count == 0 ? 0 : lines.Max(l => font.MeasureText(l)));
        }
    }

    /// <summary>Draws the layout centred on <paramref name="centerY"/>.</summary>
    public void Draw(SKCanvas canvas, Layout layout, float x, float centerY, SKColor color, TextAlign align = TextAlign.Left)
    {
        _paint.Color = color;
        float y = centerY - layout.Height / 2 + layout.LineHeight * 0.76f;
        foreach (var line in layout.Lines)
        {
            canvas.DrawText(line, x, y, align == TextAlign.Center ? SKTextAlign.Center : SKTextAlign.Left, layout.Font, _paint);
            y += layout.LineHeight;
        }
    }

    /// <summary>Layouts of a finished scene are not needed again.</summary>
    public void Forget()
    {
        foreach (var layout in _layouts.Values) layout.Font.Dispose();
        _layouts.Clear();
    }

    private static List<string> Wrap(string text, SKFont font, float width)
    {
        var lines = new List<string>();
        var line = "";
        foreach (var word in text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            var longer = line.Length == 0 ? word : line + " " + word;
            if (line.Length > 0 && font.MeasureText(longer) > width)
            {
                lines.Add(line);
                line = word;
            }
            else
            {
                line = longer;
            }
        }

        if (line.Length > 0) lines.Add(line);
        return lines;
    }

    private SKTypeface FaceFor(string text, bool bold)
    {
        var face = bold ? _bold : _regular;
        foreach (var rune in text.EnumerateRunes())
        {
            if (rune.Value > 127 && face.GetGlyph(rune.Value) == 0
                && SKFontManager.Default.MatchCharacter(face.FamilyName, face.FontStyle, null, rune.Value) is { } other) return other;
        }

        return face;
    }

    private static SKTypeface Find(SKFontStyle style)
    {
        foreach (var family in Families)
        {
            if (SKFontManager.Default.MatchFamily(family, style) is { } face
                && string.Equals(face.FamilyName, family, StringComparison.OrdinalIgnoreCase)) return face;
        }

        return SKTypeface.FromFamilyName(null, style) ?? SKTypeface.Default;
    }

    public void Dispose()
    {
        Forget();
        _paint.Dispose();
    }
}

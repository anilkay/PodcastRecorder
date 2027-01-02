using System.Globalization;
using SkiaSharp;

namespace PodcastRecorder.Video;

/// <summary>Draws one frame of the video: the scene at that time, the captions and bars that move with the voice.</summary>
internal sealed class SceneRenderer : IDisposable
{
    private const float FadeSeconds = 0.45f;
    private const float ItemSeconds = 0.6f;

    private static readonly SKColor Ink = new(0xFF, 0xFF, 0xFF);
    private static readonly SKColor Muted = new(0xB4, 0xB9, 0xD6);
    private static readonly SKColor Card = new(0x25, 0x2A, 0x4D);
    private static readonly SKColor[] Accents =
        [new(0x8B, 0x7B, 0xFF), new(0x2D, 0xD4, 0xEE), new(0xFB, 0xBF, 0x3C), new(0xF4, 0x7F, 0xB8), new(0x3D, 0xD9, 0xA0), new(0xFF, 0x94, 0x5E)];

    private readonly IReadOnlyList<VideoScene> _scenes;
    private readonly IReadOnlyList<Sentence> _captions;
    private readonly TimeSpan _length;
    private readonly string _title;
    private readonly float _w, _h, _u;
    private readonly SKRect _content;
    private readonly SKImage _background;
    private readonly SKImage? _cover;
    private readonly TextPainter _text = new();
    private readonly SKPaint _fill = new() { IsAntialias = true };
    private readonly SKPaint _stroke = new() { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round };
    private int _sceneIndex = -1;
    private int _captionIndex;

    public SceneRenderer(VideoPlan plan, int width, int height)
    {
        _scenes = plan.Scenes;
        _captions = plan.Captions;
        _length = plan.Length;
        _title = plan.Title;
        (_w, _h) = (width, height);
        // Everything is sized in thousandths of the shorter side, so all three shapes look alike.
        _u = Math.Min(width, height) / 1000f;
        bool tall = height > width;
        _content = new SKRect(70 * _u, (tall ? 300 : 230) * _u, _w - 70 * _u, _h - (tall ? 430 : 285) * _u);
        _background = DrawBackground(width, height);
        _cover = plan.Cover is { } bytes ? SKImage.FromEncodedData(bytes) : null;
    }

    public void Draw(SKCanvas canvas, TimeSpan time, float[] bands, float level)
    {
        canvas.DrawImage(_background, 0, 0);
        DrawDrift(canvas, (float)time.TotalSeconds, level);

        int index = _sceneIndex < 0 ? 0 : _sceneIndex;
        while (index + 1 < _scenes.Count && _scenes[index + 1].Start <= time) index++;
        if (index != _sceneIndex)
        {
            _sceneIndex = index;
            _text.Forget();
        }

        var scene = _scenes[index];
        float age = (float)(time - scene.Start).TotalSeconds, left = (float)(scene.End - time).TotalSeconds;
        float fade = Ease(Math.Min(index == 0 ? 1 : age / FadeSeconds, index == _scenes.Count - 1 ? 1 : left / FadeSeconds));
        using (var layer = new SKPaint { Color = SKColors.White.WithAlpha((byte)(fade * 255)) })
        {
            bool faded = fade < 0.999f;
            if (faded) canvas.SaveLayer(layer);
            canvas.Save();
            canvas.Translate(0, (1 - Ease(Math.Min(age / FadeSeconds, 1))) * (index == 0 ? 0 : 26 * _u));
            if (scene.Kind != SceneKind.Opening && scene.Title.Length > 0) DrawTitle(canvas, scene, age, index);
            DrawScene(canvas, scene, time, age, level, index);
            canvas.Restore();
            if (faded) canvas.Restore();
        }

        if (scene.Kind != SceneKind.Opening) DrawHeader(canvas);
        DrawCaption(canvas, time);
        DrawBars(canvas, time, bands);
    }

    private void DrawScene(SKCanvas canvas, VideoScene scene, TimeSpan time, float age, float level, int seed)
    {
        float Shown(int i) => ItemProgress(scene, i, time);
        switch (scene.Kind)
        {
            case SceneKind.Opening: DrawOpening(canvas, scene.Title, age, level); break;
            case SceneKind.Keywords: DrawKeywords(canvas, scene.Items, Shown, age, level, seed); break;
            case SceneKind.Points: DrawPoints(canvas, scene.Items, Shown, seed); break;
            case SceneKind.Steps: DrawSteps(canvas, scene.Items, Shown, seed); break;
            case SceneKind.Number: DrawNumber(canvas, scene.Items[0], Shown(0), seed); break;
            case SceneKind.Chart: DrawChart(canvas, scene.Items, Shown, seed); break;
            case SceneKind.Question: DrawQuestion(canvas, scene.Items[0], Shown(0), age, level, seed); break;
            default: DrawQuote(canvas, scene.Items[0], Shown(0), seed); break;
        }
    }

    /// <summary>
    /// Items come in as they are said, but never so late that a scene looks empty or an item has
    /// no time left to be read.
    /// </summary>
    private static float ItemProgress(VideoScene scene, int index, TimeSpan time)
    {
        double length = (scene.End - scene.Start).TotalSeconds;
        double said = (scene.Items[index].At - scene.Start).TotalSeconds;
        double earliest = 0.25 + index * 0.18;
        double latest = index == 0 ? 0.6 : Math.Max(earliest, length * 0.7);
        double at = Math.Clamp(said - 0.2, earliest, Math.Max(earliest, latest));
        return Ease((float)(((time - scene.Start).TotalSeconds - at) / ItemSeconds));
    }

    private static float Ease(float t)
    {
        t = Math.Clamp(t, 0, 1);
        return 1 - MathF.Pow(1 - t, 3);
    }

    private static SKColor Accent(int i) => Accents[i % Accents.Length];

    private static SKColor Alpha(SKColor color, float a) => color.WithAlpha((byte)(Math.Clamp(a, 0, 1) * 255));

    private static SKImage DrawBackground(int width, int height)
    {
        using var surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Opaque));
        using var shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(width, height),
            [new SKColor(0x10, 0x13, 0x2B), new SKColor(0x1A, 0x1B, 0x40), new SKColor(0x14, 0x22, 0x3F)], SKShaderTileMode.Clamp);
        using var paint = new SKPaint { Shader = shader, IsDither = true };
        surface.Canvas.DrawRect(0, 0, width, height, paint);
        return surface.Snapshot();
    }

    /// <summary>Large faint shapes drifting behind everything, so the picture is never still.</summary>
    private void DrawDrift(SKCanvas canvas, float t, float level)
    {
        for (int i = 0; i < 6; i++)
        {
            float x = _w * (0.5f + 0.52f * MathF.Sin(t * (0.021f + i * 0.004f) + i * 1.7f));
            float y = _h * (0.5f + 0.48f * MathF.Cos(t * (0.017f + i * 0.005f) + i * 2.3f));
            float r = (110 + 45 * i) * _u;
            var color = Alpha(Accent(i), 0.05f + 0.025f * level);
            if (i % 3 == 0)
            {
                _fill.Color = color;
                canvas.DrawCircle(x, y, r, _fill);
                continue;
            }

            _stroke.Color = color;
            _stroke.StrokeWidth = 10 * _u;
            if (i % 3 == 1)
            {
                canvas.DrawCircle(x, y, r, _stroke);
                continue;
            }

            canvas.Save();
            canvas.Translate(x, y);
            canvas.RotateRadians(t * 0.05f + i);
            canvas.DrawRoundRect(-r / 2, -r / 2, r, r, 30 * _u, 30 * _u, _stroke);
            canvas.Restore();
        }
    }

    private void DrawHeader(SKCanvas canvas)
    {
        float y = 58 * _u;
        _fill.Color = Accent(0);
        canvas.DrawCircle(80 * _u, y, 9 * _u, _fill);
        _text.Draw(canvas, _text.Fit(_title, _w - 180 * _u, 40 * _u, 27 * _u, bold: false, maxLines: 1), 104 * _u, y, Muted);
    }

    private void DrawTitle(SKCanvas canvas, VideoScene scene, float age, int seed)
    {
        float y = _content.Top - 72 * _u;
        var layout = _text.Fit(scene.Title, _content.Width, 120 * _u, 54 * _u, bold: true, maxLines: 2);
        _text.Draw(canvas, layout, _content.Left, y, Ink);
        _fill.Color = Accent(seed);
        canvas.DrawRoundRect(_content.Left, y + layout.Height / 2 + 10 * _u, 120 * _u * Ease(age / 0.8f), 8 * _u, 4 * _u, 4 * _u, _fill);
    }

    private void DrawOpening(SKCanvas canvas, string title, float age, float level)
    {
        bool tall = _h > _w * 1.2f;
        var area = new SKRect(_content.Left, 90 * _u, _content.Right, _content.Bottom);
        float r = 165 * _u;
        float cx = _w / 2, cy = area.Top + (tall ? area.Height * 0.3f : r + 50 * _u);
        for (int i = 3; i >= 1; i--)
        {
            _stroke.Color = Alpha(Accent(i - 1), 0.55f / i);
            _stroke.StrokeWidth = 7 * _u;
            canvas.DrawCircle(cx, cy, (r + i * (20 + 26 * level) * _u) * Ease((age + 0.5f) / (0.5f + i * 0.2f)), _stroke);
        }

        if (_cover is not null)
        {
            canvas.Save();
            using (var clip = new SKPath())
            {
                clip.AddCircle(cx, cy, r);
                canvas.ClipPath(clip, SKClipOperation.Intersect, antialias: true);
            }

            float side = Math.Min(_cover.Width, _cover.Height);
            var source = SKRect.Create((_cover.Width - side) / 2, (_cover.Height - side) / 2, side, side);
            canvas.DrawImage(_cover, source, new SKRect(cx - r, cy - r, cx + r, cy + r), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
            canvas.Restore();
        }
        else
        {
            _fill.Color = Accent(0);
            canvas.DrawCircle(cx, cy, r, _fill);
            DrawMicrophone(canvas, cx, cy, r);
        }

        float top = cy + r + 90 * _u;
        var layout = _text.Fit(title, area.Width, area.Bottom - top, 92 * _u, bold: true, maxLines: 4);
        _text.Draw(canvas, layout, cx, top + Math.Max(layout.Height, (area.Bottom - top) * 0.6f) / 2, Ink, TextAlign.Center);
    }

    private void DrawMicrophone(SKCanvas canvas, float cx, float cy, float r)
    {
        _fill.Color = Ink;
        canvas.DrawRoundRect(cx - r * 0.2f, cy - r * 0.58f, r * 0.4f, r * 0.72f, r * 0.2f, r * 0.2f, _fill);
        _stroke.Color = Ink;
        _stroke.StrokeWidth = r * 0.075f;
        canvas.DrawArc(new SKRect(cx - r * 0.36f, cy - r * 0.4f, cx + r * 0.36f, cy + r * 0.32f), 0, 180, false, _stroke);
        canvas.DrawLine(cx, cy + r * 0.32f, cx, cy + r * 0.55f, _stroke);
        canvas.DrawLine(cx - r * 0.2f, cy + r * 0.55f, cx + r * 0.2f, cy + r * 0.55f, _stroke);
    }

    /// <summary>A mind map: the main word in the middle, the others around it.</summary>
    private void DrawKeywords(SKCanvas canvas, IReadOnlyList<SceneItem> items, Func<int, float> shown, float age, float level, int seed)
    {
        float cx = _content.MidX, cy = _content.MidY;
        bool tall = _content.Height > _content.Width;
        float main = Math.Min(Math.Min(_content.Width, _content.Height) * 0.27f, 150 * _u), small = main * 0.78f;
        // Bubbles may be wider than the ring is high, so they spread along the longer side.
        float rx = Math.Min(_content.Width / 2 - small * 1.25f, tall ? 400 * _u : 640 * _u), ry = Math.Min(_content.Height / 2 - small * 0.62f, 420 * _u);
        int around = items.Count - 1;
        var centers = new SKPoint[items.Count];
        for (int i = 1; i <= around; i++)
        {
            // Alternately on either side of the middle, spread along it, so none lands on the main bubble.
            int side = i % 2 == 1 ? 1 : -1, row = (i - 1) / 2, rows = side == 1 ? (around + 1) / 2 : around / 2;
            float along = rows == 1 ? 0 : -1 + 2f * row / (rows - 1);
            // The middle one of three stands further out, as on a circle.
            float across = side * (along == 0 ? 1 : 0.82f);
            float bob = MathF.Sin(age * 0.9f + i * 1.9f) * 7 * _u;
            centers[i] = tall ? new SKPoint(cx + rx * along, cy + ry * across + bob) : new SKPoint(cx + rx * across, cy + ry * along + bob);
            float p = shown(i);
            _stroke.Color = Alpha(Accent(seed + i), 0.7f * p);
            _stroke.StrokeWidth = 5 * _u;
            if (p > 0) canvas.DrawLine(cx, cy, cx + (centers[i].X - cx) * p, cy + (centers[i].Y - cy) * p, _stroke);
        }

        for (int i = 1; i <= around; i++)
        {
            float p = shown(i);
            if (p <= 0) continue;
            var box = new SKRect(-small * 1.2f, -small * 0.5f, small * 1.2f, small * 0.5f);
            canvas.Save();
            canvas.Translate(cx + (centers[i].X - cx) * p, cy + (centers[i].Y - cy) * p);
            canvas.Scale(0.5f + 0.5f * p);
            _fill.Color = Alpha(Card, p);
            canvas.DrawRoundRect(box, small * 0.5f, small * 0.5f, _fill);
            _stroke.Color = Alpha(Accent(seed + i), p);
            canvas.DrawRoundRect(box, small * 0.5f, small * 0.5f, _stroke);
            _text.Draw(canvas, _text.Fit(items[i].Text, box.Width - 44 * _u, box.Height - 10 * _u, 42 * _u, bold: true, maxLines: 2), 0, 0, Alpha(Ink, p), TextAlign.Center);
            canvas.Restore();
        }

        float m = main * shown(0) * (1 + 0.07f * level);
        if (m <= 1) return;
        _fill.Color = Alpha(Accent(seed), 0.22f);
        canvas.DrawCircle(cx, cy, m * 1.16f, _fill);
        _fill.Color = Accent(seed);
        canvas.DrawCircle(cx, cy, m, _fill);
        _text.Draw(canvas, _text.Fit(items[0].Text, main * 1.75f, main, 56 * _u, bold: true, maxLines: 2), cx, cy, new SKColor(0x10, 0x13, 0x2B), TextAlign.Center);
    }

    private void DrawPoints(SKCanvas canvas, IReadOnlyList<SceneItem> items, Func<int, float> shown, int seed)
    {
        float gap = 20 * _u;
        float h = Math.Min((_content.Height - gap * (items.Count - 1)) / items.Count, 150 * _u);
        float y = _content.MidY - (h * items.Count + gap * (items.Count - 1)) / 2;
        for (int i = 0; i < items.Count; i++, y += h + gap)
        {
            float p = shown(i);
            if (p <= 0) continue;
            var box = SKRect.Create(_content.Left - (1 - p) * 90 * _u, y, _content.Width, h);
            _fill.Color = Alpha(Card, 0.92f * p);
            canvas.DrawRoundRect(box, 24 * _u, 24 * _u, _fill);
            float r = h * 0.29f, x = box.Left + h * 0.55f;
            _fill.Color = Alpha(Accent(seed + i), p);
            DrawMark(canvas, i, x, box.MidY, r);
            _text.Draw(canvas, _text.Fit(items[i].Text, box.Width - h * 1.1f - 40 * _u, h - 16 * _u, 46 * _u, bold: false, maxLines: 2), box.Left + h * 1.1f, box.MidY, Alpha(Ink, p));
        }
    }

    /// <summary>A different shape for each point: circle, square, triangle, diamond, hexagon.</summary>
    private void DrawMark(SKCanvas canvas, int i, float x, float y, float r)
    {
        int sides = (i % 5) switch { 1 => 4, 2 => 3, 3 => 4, 4 => 6, _ => 0 };
        if (sides == 0)
        {
            canvas.DrawCircle(x, y, r, _fill);
            return;
        }

        double turn = i % 5 == 1 ? Math.PI / 4 : -Math.PI / 2;
        using var path = new SKPath();
        for (int k = 0; k < sides; k++)
        {
            double a = turn + k * 2 * Math.PI / sides;
            var point = new SKPoint(x + r * 1.15f * (float)Math.Cos(a), y + r * 1.15f * (float)Math.Sin(a));
            if (k == 0) path.MoveTo(point);
            else path.LineTo(point);
        }

        path.Close();
        canvas.DrawPath(path, _fill);
    }

    /// <summary>A numbered flow: left to right, or downwards when there is no room beside.</summary>
    private void DrawSteps(SKCanvas canvas, IReadOnlyList<SceneItem> items, Func<int, float> shown, int seed)
    {
        int n = items.Count;
        bool down = _content.Width < n * 250 * _u;
        float r = Math.Min(62 * _u, _content.Height / n * 0.38f);
        float step = down ? Math.Min(_content.Height / n, 190 * _u) : _content.Width / n;
        float firstY = _content.MidY - step * (n - 1) / 2;
        SKPoint Center(int i) => down ? new(_content.Left + r + 10 * _u, firstY + step * i) : new(_content.Left + step * (i + 0.5f), _content.Top + _content.Height * 0.3f);

        for (int i = 1; i < n; i++)
        {
            float p = shown(i);
            if (p <= 0) continue;
            SKPoint a = Center(i - 1), b = Center(i);
            float dx = down ? 0 : 1, dy = down ? 1 : 0, clear = r + 14 * _u;
            var from = new SKPoint(a.X + dx * clear, a.Y + dy * clear);
            var to = new SKPoint(b.X - dx * clear, b.Y - dy * clear);
            var tip = new SKPoint(from.X + (to.X - from.X) * p, from.Y + (to.Y - from.Y) * p);
            _stroke.Color = Alpha(Muted, 0.8f);
            _stroke.StrokeWidth = 6 * _u;
            canvas.DrawLine(from, tip, _stroke);
            float head = Math.Min(16 * _u, r * 0.3f);
            canvas.DrawLine(tip.X, tip.Y, tip.X - dx * head - dy * head, tip.Y - dy * head - dx * head, _stroke);
            canvas.DrawLine(tip.X, tip.Y, tip.X - dx * head + dy * head, tip.Y - dy * head + dx * head, _stroke);
        }

        for (int i = 0; i < n; i++)
        {
            float p = shown(i);
            if (p <= 0) continue;
            var c = Center(i);
            _fill.Color = Alpha(Accent(seed + i), p);
            canvas.DrawCircle(c, r * (0.4f + 0.6f * p), _fill);
            _text.Draw(canvas, _text.Fit((i + 1).ToString(CultureInfo.InvariantCulture), r * 2, r * 2, r * 0.95f, bold: true), c.X, c.Y, Alpha(new SKColor(0x10, 0x13, 0x2B), p), TextAlign.Center);
            if (down)
            {
                float x = c.X + r + 34 * _u;
                _text.Draw(canvas, _text.Fit(items[i].Text, _content.Right - x, step - 14 * _u, 44 * _u, bold: false, maxLines: 3), x, c.Y, Alpha(Ink, p));
            }
            else
            {
                float top = c.Y + r + 30 * _u;
                var layout = _text.Fit(items[i].Text, step - 36 * _u, _content.Bottom - top, 42 * _u, bold: false, maxLines: 5);
                _text.Draw(canvas, layout, c.X, top + layout.Height / 2, Alpha(Ink, p), TextAlign.Center);
            }
        }
    }

    private void DrawNumber(SKCanvas canvas, SceneItem item, float p, int seed)
    {
        bool beside = _content.Width > _content.Height * 1.5f;
        float r = Math.Min(beside ? _content.Height * 0.44f : _content.Height * 0.27f, 250 * _u);
        float cx = beside ? _content.Left + _content.Width * 0.27f : _content.MidX;
        float cy = beside ? _content.MidY : _content.Top + r + 20 * _u;
        float thickness = r * 0.2f;
        var ring = new SKRect(cx - r + thickness / 2, cy - r + thickness / 2, cx + r - thickness / 2, cy + r - thickness / 2);
        _stroke.StrokeWidth = thickness;
        if (item.IsPercent)
        {
            _stroke.Color = Card;
            canvas.DrawOval(ring, _stroke);
            _stroke.Color = Accent(seed);
            float sweep = 360 * (float)Math.Clamp(item.Value!.Value / 100, 0, 1) * p;
            if (sweep >= 359.9f) canvas.DrawOval(ring, _stroke);
            else if (sweep > 0.5f) canvas.DrawArc(ring, -90, sweep, false, _stroke);
        }
        else
        {
            // No whole to be a part of: a plain disc, not a ring that would read as a share.
            _fill.Color = Alpha(Accent(seed), 0.2f);
            canvas.DrawCircle(cx, cy, r * (0.6f + 0.4f * p), _fill);
        }

        _text.Draw(canvas, _text.Fit(item.ValueText ?? "", r * (item.IsPercent ? 1.35f : 1.7f), r * 1.2f, 130 * _u, bold: true, maxLines: 3), cx, cy, Alpha(Ink, p), TextAlign.Center);
        if (beside)
        {
            float x = cx + r + 70 * _u;
            _text.Draw(canvas, _text.Fit(item.Text, _content.Right - x, _content.Height, 50 * _u, bold: false), x, cy, Alpha(Ink, p));
        }
        else
        {
            float top = cy + r + 40 * _u;
            var layout = _text.Fit(item.Text, _content.Width, _content.Bottom - top, 48 * _u, bold: false);
            _text.Draw(canvas, layout, _content.MidX, top + layout.Height / 2, Alpha(Ink, p), TextAlign.Center);
        }
    }

    /// <summary>Horizontal bars from a common zero. One colour: the bars are one series.</summary>
    private void DrawChart(SKCanvas canvas, IReadOnlyList<SceneItem> items, Func<int, float> shown, int seed)
    {
        double top = items.Max(i => i.Value ?? 0);
        if (top <= 0) top = 1;
        float row = Math.Min(_content.Height / items.Count, 165 * _u), bar = row * 0.4f;
        float valueWidth = Math.Min(300 * _u, _content.Width * 0.32f);
        float room = _content.Width - valueWidth;
        float y = _content.MidY - row * items.Count / 2;
        for (int i = 0; i < items.Count; i++, y += row)
        {
            float p = shown(i);
            if (p <= 0) continue;
            _text.Draw(canvas, _text.Fit(items[i].Text, _content.Width, row * 0.46f, 38 * _u, bold: false, maxLines: 1), _content.Left, y + row * 0.24f, Alpha(Muted, p));
            float width = room * (float)((items[i].Value ?? 0) / top) * p, by = y + row * 0.48f;
            _fill.Color = Alpha(Card, 0.7f * p);
            canvas.DrawRoundRect(_content.Left, by, room, bar, 8 * _u, 8 * _u, _fill);
            _fill.Color = Accent(seed);
            canvas.DrawRoundRect(_content.Left, by, Math.Max(width, 4 * _u), bar, 8 * _u, 8 * _u, _fill);
            _text.Draw(canvas, _text.Fit(items[i].ValueText ?? "", valueWidth - 24 * _u, row * 0.6f, 46 * _u, bold: true, maxLines: 2), _content.Left + room + 24 * _u, by + bar / 2, Alpha(Ink, p));
        }
    }

    private void DrawQuote(SKCanvas canvas, SceneItem item, float p, int seed)
    {
        _fill.Color = Alpha(Card, 0.75f * p);
        canvas.DrawRoundRect(_content, 36 * _u, 36 * _u, _fill);
        _fill.Color = Alpha(Accent(seed), p);
        canvas.DrawRoundRect(_content.Left, _content.Top, 14 * _u, _content.Height * p, 7 * _u, 7 * _u, _fill);
        // Quotation marks out of shapes, so they look the same in every font.
        for (int i = 0; i < 2; i++)
        {
            float x = _content.Left + (92 + i * 62) * _u, y = _content.Top + 76 * _u, r = 23 * _u;
            canvas.DrawCircle(x, y, r, _fill);
            _stroke.Color = _fill.Color;
            _stroke.StrokeWidth = 12 * _u;
            canvas.DrawArc(new SKRect(x - r + 6 * _u, y - r - 12 * _u, x + r + 24 * _u, y + r + 12 * _u), 180, 70, false, _stroke);
        }

        float top = _content.Top + 125 * _u;
        var layout = _text.Fit(item.Text, _content.Width - 140 * _u, _content.Bottom - top - 30 * _u, 62 * _u, bold: false);
        _text.Draw(canvas, layout, _content.Left + 70 * _u, (top + _content.Bottom - 30 * _u) / 2, Alpha(Ink, p));
    }

    private void DrawQuestion(SKCanvas canvas, SceneItem item, float p, float age, float level, int seed)
    {
        bool beside = _content.Width > _content.Height * 1.5f;
        float r = Math.Min(beside ? _content.Height * 0.34f : _content.Height * 0.21f, 190 * _u);
        float cx = beside ? _content.Left + r * 1.45f : _content.MidX, cy = beside ? _content.MidY : _content.Top + r * 1.4f;
        for (int i = 0; i < 3; i++)
        {
            float wave = (age * 0.35f + i / 3f) % 1;
            _stroke.Color = Alpha(Accent(seed), (1 - wave) * (0.35f + 0.3f * level) * p);
            _stroke.StrokeWidth = 6 * _u;
            canvas.DrawCircle(cx, cy, r * (1 + 0.42f * wave), _stroke);
        }

        _fill.Color = Alpha(Accent(seed), p);
        canvas.DrawCircle(cx, cy, r * (0.6f + 0.4f * p), _fill);
        _text.Draw(canvas, _text.Fit("?", r * 2, r * 2, r * 1.3f, bold: true), cx, cy, Alpha(new SKColor(0x10, 0x13, 0x2B), p), TextAlign.Center);
        if (beside)
        {
            float x = cx + r * 1.45f + 50 * _u;
            _text.Draw(canvas, _text.Fit(item.Text, _content.Right - x, _content.Height, 64 * _u, bold: true), x, cy, Alpha(Ink, p));
        }
        else
        {
            float top = cy + r * 1.45f + 20 * _u;
            var layout = _text.Fit(item.Text, _content.Width, _content.Bottom - top, 60 * _u, bold: true);
            _text.Draw(canvas, layout, _content.MidX, top + layout.Height / 2, Alpha(Ink, p), TextAlign.Center);
        }
    }

    private void DrawCaption(SKCanvas canvas, TimeSpan time)
    {
        while (_captionIndex < _captions.Count && _captions[_captionIndex].End <= time) _captionIndex++;
        if (_captionIndex >= _captions.Count || _captions[_captionIndex].Start > time) return;
        var layout = _text.Fit(_captions[_captionIndex].Text, _w - 200 * _u, 110 * _u, 36 * _u, bold: false, maxLines: 3);
        float y = _h - (_h > _w ? 290 : 205) * _u;
        _fill.Color = new SKColor(0x08, 0x0A, 0x18, 0xB8);
        canvas.DrawRoundRect(_w / 2 - layout.Width / 2 - 26 * _u, y - layout.Height / 2 - 10 * _u, layout.Width + 52 * _u, layout.Height + 20 * _u, 18 * _u, 18 * _u, _fill);
        _text.Draw(canvas, layout, _w / 2, y, Ink, TextAlign.Center);
    }

    private void DrawBars(SKCanvas canvas, TimeSpan time, float[] bands)
    {
        float left = 70 * _u, width = _w - 2 * left, bottom = _h - 42 * _u, slot = width / bands.Length, high = (_h > _w ? 130 : 78) * _u;
        for (int i = 0; i < bands.Length; i++)
        {
            float h = Math.Max(high * bands[i], 5 * _u), t = i / (float)(bands.Length - 1);
            _fill.Color = Mix(Accent(0), Accent(1), t).WithAlpha(0xE0);
            canvas.DrawRoundRect(left + i * slot + slot * 0.18f, bottom - h, slot * 0.64f, h, Math.Min(slot * 0.32f, h / 2), Math.Min(slot * 0.32f, h / 2), _fill);
        }

        float y = _h - 22 * _u, done = (float)Math.Clamp(time / _length, 0, 1);
        _fill.Color = Card;
        canvas.DrawRoundRect(left, y, width, 7 * _u, 3.5f * _u, 3.5f * _u, _fill);
        _fill.Color = Ink;
        canvas.DrawRoundRect(left, y, Math.Max(width * done, 7 * _u), 7 * _u, 3.5f * _u, 3.5f * _u, _fill);
    }

    private static SKColor Mix(SKColor a, SKColor b, float t) =>
        new((byte)(a.Red + (b.Red - a.Red) * t), (byte)(a.Green + (b.Green - a.Green) * t), (byte)(a.Blue + (b.Blue - a.Blue) * t));

    public void Dispose()
    {
        _background.Dispose();
        _cover?.Dispose();
        _text.Dispose();
        _fill.Dispose();
        _stroke.Dispose();
    }
}

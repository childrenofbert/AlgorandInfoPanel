using SkiaSharp;

namespace InfoPanel.Algorand;

internal static class StatusArt
{
    private static readonly Dictionary<string, SKColor> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["green"] = new SKColor(61, 220, 120),
        ["yellow"] = new SKColor(245, 196, 54),
        ["red"] = new SKColor(255, 84, 84),
        ["orange"] = new SKColor(255, 159, 64),
        ["white"] = SKColors.White,
        ["teal"] = new SKColor(46, 230, 199),
        ["gold"] = new SKColor(245, 193, 108),
        ["blue"] = new SKColor(120, 176, 255),
    };

    public static bool TryParse(string? text, out SKColor color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        text = text.Trim();
        if (Names.TryGetValue(text, out color))
            return true;

        string hex = text.StartsWith('#') ? text[1..] : text;
        if (hex.Length is not (3 or 6 or 8) || !IsHex(hex))
            return false;

        if (hex.Length == 3)
            hex = string.Concat(hex[0], hex[0], hex[1], hex[1], hex[2], hex[2]);

        color = new SKColor(
            Convert.ToByte(hex[..2], 16),
            Convert.ToByte(hex[2..4], 16),
            Convert.ToByte(hex[4..6], 16),
            hex.Length == 8 ? Convert.ToByte(hex[6..8], 16) : (byte)255);
        return true;
    }

    public static void Word(SKCanvas canvas, int width, int height, string text, SKColor color)
    {
        canvas.Clear(SKColors.Transparent);
        using var typeface = Face(bold: true);
        using var font = new SKFont(typeface, Math.Max(28, height * 0.62f));
        float max = Math.Max(1, width - 48);
        float measured = font.MeasureText(text);
        if (measured > max)
            font.Size *= max / measured;

        using var paint = new SKPaint { IsAntialias = true, Color = color };
        float textWidth = font.MeasureText(text);
        canvas.DrawText(text, (width - textWidth) / 2f, height / 2f + font.Size * 0.34f, font, paint);
    }

    public static void Lamp(SKCanvas canvas, int width, int height, SKColor color, double seconds)
    {
        canvas.Clear(SKColors.Transparent);
        float radius = Math.Min(width, height) * 0.26f;
        float cx = width / 2f;
        float cy = height / 2f;
        float pulse = 0.5f + 0.5f * MathF.Sin((float)(seconds * (Math.PI * 2 / 3.6)));
        float drift = (float)(seconds * (Math.PI * 2 / 7.5));
        float ox = MathF.Cos(drift) * radius * 0.07f;
        float oy = MathF.Sin(drift) * radius * 0.05f;
        var hot = Mix(color, SKColors.White, 0.70f + pulse * 0.14f);
        var edge = Mix(color, new SKColor(8, 10, 12), 0.62f);

        using (var haloShader = SKShader.CreateRadialGradient(
            new SKPoint(cx, cy),
            radius * 1.72f,
            [color.WithAlpha(150), color.WithAlpha(48), color.WithAlpha(0)],
            [0f, 0.42f, 1f],
            SKShaderTileMode.Clamp))
        using (var halo = new SKPaint { IsAntialias = true, Shader = haloShader })
            canvas.DrawCircle(cx, cy, radius * 1.72f, halo);

        float bezel = radius * 1.18f;
        using (var housing = new SKPaint { IsAntialias = true, Color = new SKColor(16, 20, 22) })
            canvas.DrawCircle(cx, cy, bezel, housing);
        using (var rim = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = Math.Max(2f, radius * 0.055f),
            Color = new SKColor(78, 90, 94),
        })
            canvas.DrawCircle(cx, cy, bezel - rim.StrokeWidth * 0.5f, rim);
        using (var rimLight = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = Math.Max(2f, radius * 0.035f),
            StrokeCap = SKStrokeCap.Round,
            Color = new SKColor(230, 238, 236, 120),
        })
        {
            var ring = new SKRect(cx - bezel, cy - bezel, cx + bezel, cy + bezel);
            canvas.DrawArc(ring, 206, 78, false, rimLight);
        }

        using (var lensShader = SKShader.CreateRadialGradient(
            new SKPoint(cx - radius * 0.18f + ox, cy - radius * 0.22f + oy),
            radius * 1.25f,
            [hot, color, edge],
            [0f, 0.38f, 1f],
            SKShaderTileMode.Clamp))
        using (var lens = new SKPaint { IsAntialias = true, Shader = lensShader })
            canvas.DrawCircle(cx, cy, radius, lens);

        using (var shadeShader = SKShader.CreateRadialGradient(
            new SKPoint(cx + radius * 0.15f, cy + radius * 0.35f),
            radius * 0.95f,
            [new SKColor(0, 0, 0, 0), new SKColor(0, 0, 0, 80)],
            [0.35f, 1f],
            SKShaderTileMode.Clamp))
        using (var shade = new SKPaint { IsAntialias = true, Shader = shadeShader })
            canvas.DrawCircle(cx, cy, radius, shade);

        canvas.Save();
        using (var clip = new SKPath())
        {
            clip.AddCircle(cx, cy, radius * 0.96f);
            canvas.ClipPath(clip, SKClipOperation.Intersect, true);
        }

        byte bloom = (byte)(48 + pulse * 42);
        using (var bloomShader = SKShader.CreateRadialGradient(
            new SKPoint(cx + ox * 1.4f, cy + oy * 1.4f),
            radius * (0.62f + pulse * 0.08f),
            [new SKColor(255, 255, 255, bloom), color.WithAlpha((byte)(bloom / 3)), new SKColor(255, 255, 255, 0)],
            [0f, 0.45f, 1f],
            SKShaderTileMode.Clamp))
        using (var bloomPaint = new SKPaint { IsAntialias = true, Shader = bloomShader })
            canvas.DrawCircle(cx, cy, radius, bloomPaint);
        canvas.Restore();

        using (var shineShader = SKShader.CreateRadialGradient(
            new SKPoint(cx - radius * 0.32f, cy - radius * 0.36f),
            radius * 0.48f,
            [new SKColor(255, 255, 255, 185), new SKColor(255, 255, 255, 0)],
            [0f, 1f],
            SKShaderTileMode.Clamp))
        using (var shine = new SKPaint { IsAntialias = true, Shader = shineShader })
            canvas.DrawCircle(cx - radius * 0.26f, cy - radius * 0.30f, radius * 0.36f, shine);
    }

    private static SKColor Mix(SKColor from, SKColor to, float amount)
    {
        byte MixChannel(byte start, byte end) => (byte)(start + (end - start) * amount);
        return new SKColor(
            MixChannel(from.Red, to.Red),
            MixChannel(from.Green, to.Green),
            MixChannel(from.Blue, to.Blue),
            MixChannel(from.Alpha, to.Alpha));
    }

    private static bool IsHex(string text)
    {
        foreach (char c in text)
        {
            bool digit = c is >= '0' and <= '9';
            bool upper = c is >= 'A' and <= 'F';
            bool lower = c is >= 'a' and <= 'f';
            if (!digit && !upper && !lower)
                return false;
        }

        return true;
    }

    private static SKTypeface Face(bool bold)
    {
        var style = bold ? SKFontStyle.Bold : SKFontStyle.Normal;
        return SKTypeface.FromFamilyName("Segoe UI", style) ?? SKTypeface.CreateDefault();
    }
}

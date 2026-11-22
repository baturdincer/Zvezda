using System;
using Xunit;
using Zvezda;

public class UiMathTests
{
    [Theory]
    [InlineData(1280, 720, 1.0)]
    [InlineData(1920, 1080, 1.5)]
    [InlineData(2560, 1440, 2.0)]
    [InlineData(3440, 1440, 2.0)]     // ultrawide: the height limits the scale
    [InlineData(1024, 600, 0.8)]      // 0.8 (width) vs 0.833 (height) -> the smaller one, which is the clamp floor
    [InlineData(1366, 768, 1.0667)]
    [InlineData(640, 360, 0.8)]       // below the floor
    [InlineData(7680, 4320, 2.5)]     // above the ceiling
    public void Factor_follows_the_limiting_axis_and_is_clamped(float w, float h, double expected)
    {
        Assert.Equal(expected, UiMath.Factor(w, h), 3);
    }

    [Theory]
    [InlineData(1280, 720, 1280, 720)]
    [InlineData(1920, 1080, 1280, 720)]
    [InlineData(2560, 1440, 1280, 720)]
    [InlineData(1024, 600, 1280, 750)]
    [InlineData(1024, 768, 1280, 960)]
    public void Logical_screen_is_the_real_screen_divided_by_the_factor(float w, float h, double lw, double lh)
    {
        float f = UiMath.Factor(w, h);
        Assert.Equal(lw, w / f, 1);
        Assert.Equal(lh, h / f, 1);
    }

    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(1024, 600)]
    [InlineData(2560, 1440)]
    public void Logical_screen_always_covers_the_real_screen_exactly(float w, float h)
    {
        float scale = UiMath.PixelsPerUnit(UiMath.Factor(w, h), 1f);
        Assert.Equal(w, w / UiMath.Factor(w, h) * scale, 2);
        Assert.Equal(h, h / UiMath.Factor(w, h) * scale, 2);
    }

    [Fact]
    public void Pixel_to_gui_flips_y_and_divides_by_the_scale()
    {
        // 1920x1080, scale 1.5. Bottom-left pixel (0,0) is the bottom-left of the logical screen (0, 720).
        UiMath.PixelToGui(0, 0, 1080, 1.5f, out float x, out float y);
        Assert.Equal(0f, x, 3); Assert.Equal(720f, y, 3);
        // top-right pixel (1920,1080) is logical (1280, 0)
        UiMath.PixelToGui(1920, 1080, 1080, 1.5f, out x, out y);
        Assert.Equal(1280f, x, 3); Assert.Equal(0f, y, 3);
        // mouse over the middle of a panel at logical (900..1272, 40..712): pixel (1620, 540)
        UiMath.PixelToGui(1620, 540, 1080, 1.5f, out x, out y);
        Assert.Equal(1080f, x, 3); Assert.Equal(360f, y, 3);
    }

    [Fact]
    public void Panel_hit_test_agrees_with_what_is_drawn_at_every_scale()
    {
        // A panel drawn at logical rect R covers real pixels R*scale. A pixel just inside must hit, just outside must miss.
        foreach (var (w, h) in new[] { (1024f, 600f), (1280f, 720f), (1920f, 1080f), (2560f, 1440f), (3440f, 1440f) })
        {
            float scale = UiMath.Factor(w, h);
            const float rx = 900f, ry = 40f, rw = 300f, rh = 400f;
            float pxLeft = rx * scale, pxRight = (rx + rw) * scale, pxTop = h - ry * scale, pxBottom = h - (ry + rh) * scale;
            Assert.True(Inside(pxLeft + 1, pxTop - 1, h, scale, rx, ry, rw, rh));
            Assert.True(Inside(pxRight - 1, pxBottom + 1, h, scale, rx, ry, rw, rh));
            Assert.False(Inside(pxLeft - 2, pxTop - 1, h, scale, rx, ry, rw, rh));
            Assert.False(Inside(pxRight + 2, pxBottom + 1, h, scale, rx, ry, rw, rh));
            Assert.False(Inside(pxLeft + 1, pxTop + 2, h, scale, rx, ry, rw, rh));
            Assert.False(Inside(pxLeft + 1, pxBottom - 2, h, scale, rx, ry, rw, rh));
        }
    }

    static bool Inside(float px, float py, float screenH, float scale, float rx, float ry, float rw, float rh)
    {
        UiMath.PixelToGui(px, py, screenH, scale, out float gx, out float gy);
        return gx >= rx && gx <= rx + rw && gy >= ry && gy <= ry + rh;
    }

    [Fact]
    public void Virtual_screen_shrinks_to_fit_the_real_one()
    {
        // preview 2560x1440 inside a 1920x1080 window: factor 2, shrunk by 0.75 -> 1.5 pixels per unit, logical 1280x720
        float f = UiMath.Factor(2560, 1440);
        float fit = UiMath.FitToReal(1920, 1080, 2560, 1440);
        Assert.Equal(0.75f, fit, 3);
        Assert.Equal(1.5f, UiMath.PixelsPerUnit(f, fit), 3);
        Assert.Equal(1280f, 2560f / f, 1);
        // no virtual screen -> unchanged
        Assert.Equal(1f, UiMath.FitToReal(1920, 1080, 0, 0));
    }

    [Theory]
    [InlineData(700, 138, 4, 4)]
    [InlineData(300, 138, 4, 2)]
    [InlineData(100, 138, 4, 1)]      // always at least one column
    [InlineData(142, 138, 4, 1)]
    [InlineData(280, 138, 4, 2)]      // exactly two minimum-size items
    public void Columns(float avail, float min, float gap, int expected)
    {
        Assert.Equal(expected, UiMath.Columns(avail, min, gap));
    }

    [Theory]
    [InlineData(700, 4, 4)]
    [InlineData(300, 2, 4)]
    [InlineData(100, 1, 4)]
    public void Items_fill_the_row_without_exceeding_it(float avail, int cols, float gap)
    {
        float w = UiMath.ItemWidth(avail, cols, gap);
        Assert.Equal(avail, w * cols + gap * (cols - 1), 3);
    }

    [Fact]
    public void Rows_never_exceed_their_capacity_unless_a_single_item_is_wider()
    {
        var rng = new Random(7);
        for (int trial = 0; trial < 500; trial++)
        {
            int n = rng.Next(0, 14);
            var widths = new float[n];
            for (int i = 0; i < n; i++) widths[i] = 40 + (float)rng.NextDouble() * 160;
            float first = 150 + (float)rng.NextDouble() * 500, other = first + 100;
            int[] rows = UiMath.AssignRows(widths, 16f, first, other);
            Assert.Equal(n, rows.Length);
            for (int i = 1; i < n; i++) Assert.True(rows[i] == rows[i - 1] || rows[i] == rows[i - 1] + 1);
            for (int r = 0; r < UiMath.RowCount(rows); r++)
            {
                float used = 0; int count = 0;
                for (int i = 0; i < n; i++) if (rows[i] == r) { used += (count > 0 ? 16f : 0f) + widths[i]; count++; }
                float cap = r == 0 ? first : other;
                Assert.True(count <= 1 || used <= cap + 0.51f, $"row {r}: {used} > {cap}");
            }
        }
    }

    [Fact]
    public void Top_bar_chips_shrink_the_font_first_and_then_wrap()
    {
        // faction + six resources + population; widths measured at font 13, and the same at font 11 (about 85 %)
        float[] at13 = { 150, 96, 96, 84, 96, 120, 100, 170 };
        float[] at11 = Array.ConvertAll(at13, w => w * 0.85f);
        float first(float screen) => screen - 20f - 330f - 16f;
        float other(float screen) => screen - 20f;

        // 1280 wide: 13 pt needs two rows, 11 pt fits one -> GameUI picks the smaller font and keeps a one-row bar
        Assert.Equal(2, UiMath.RowCount(UiMath.AssignRows(at13, 16f, first(1280), other(1280))));
        Assert.Equal(1, UiMath.RowCount(UiMath.AssignRows(at11, 16f, first(1280), other(1280))));
        // very narrow logical screens still produce a valid multi-row layout instead of overflowing
        Assert.True(UiMath.RowCount(UiMath.AssignRows(at11, 16f, first(700), other(700))) >= 2);
        // wide screens need no shrinking
        Assert.Equal(1, UiMath.RowCount(UiMath.AssignRows(at13, 16f, first(1720), other(1720))));
    }

    [Fact]
    public void Empty_input_is_one_row()
    {
        Assert.Equal(1, UiMath.RowCount(UiMath.AssignRows(new float[0], 8f, 100f, 100f)));
    }
}

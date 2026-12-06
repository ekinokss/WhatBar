using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.UI;

namespace WhatBar.Widget.UI;

/// <summary>Small builders shared by the taskbar preview and the flyout.</summary>
internal static class Ui
{
    public static readonly Color WhatBarAccent = Color.FromArgb(255, 15, 108, 189);
    public static readonly Color BadgeRed = Color.FromArgb(255, 217, 48, 37);
    public static readonly Color CautionAmber = Color.FromArgb(255, 183, 121, 31);
    public static readonly Color CriticalRed = Color.FromArgb(255, 196, 43, 28);
    public static readonly Color NeutralGray = Color.FromArgb(255, 107, 114, 128);

    private static readonly Color[] AvatarPalette =
    {
        Color.FromArgb(255, 15, 118, 110),
        Color.FromArgb(255, 29, 78, 216),
        Color.FromArgb(255, 126, 34, 206),
        Color.FromArgb(255, 180, 83, 9),
        Color.FromArgb(255, 190, 18, 60),
        Color.FromArgb(255, 67, 56, 202),
    };

    public static Style Style(string key) => (Style)Application.Current.Resources[key];

    public static Brush Brush(string key) => (Brush)Application.Current.Resources[key];

    public static SolidColorBrush Solid(Color color) => new(color);

    public static SolidColorBrush Tinted(Color color, byte alpha) =>
        new(Color.FromArgb(alpha, color.R, color.G, color.B));

    public static TextBlock Text(string text, string styleKey, bool wrap = false) => new()
    {
        Text = text,
        Style = Style(styleKey),
        TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
    };

    public static FontIcon Icon(string glyph, double size, Brush foreground) => new()
    {
        Glyph = glyph,
        FontSize = size,
        Foreground = foreground,
    };

    public static LinearGradientBrush WhatBarGradient() => new()
    {
        StartPoint = new Point(0, 0),
        EndPoint = new Point(1, 1),
        GradientStops =
        {
            new GradientStop { Color = Color.FromArgb(255, 11, 79, 156), Offset = 0 },
            new GradientStop { Color = Color.FromArgb(255, 24, 167, 201), Offset = 1 },
        },
    };

    /// <summary>The original WhatBar rounded-square W mark.</summary>
    public static Grid WhatBarMark(double size)
    {
        var mark = new Grid { Width = size, Height = size };
        mark.Children.Add(new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size * 0.22),
            Background = WhatBarGradient(),
            Child = WhatBarGlyph(size * 0.58),
        });
        return mark;
    }

    public static TextBlock WhatBarGlyph(double size) => new()
    {
        Text = "W",
        Foreground = Solid(Colors.White),
        FontFamily = new FontFamily("Segoe UI"),
        FontWeight = FontWeights.Black,
        FontSize = size,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    };

    public static Border Avatar(string displayName)
    {
        var index = 0;
        foreach (var character in displayName)
        {
            index = (index * 31 + character) & 0x7fffffff;
        }

        return new Border
        {
            Width = 38,
            Height = 38,
            CornerRadius = new CornerRadius(19),
            Background = Solid(AvatarPalette[index % AvatarPalette.Length]),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = Initials(displayName),
                Foreground = Solid(Colors.White),
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
    }

    public static Border UnreadBadge(int count)
    {
        var text = count > 99 ? "99+" : count.ToString();
        var badge = new Border
        {
            MinWidth = 18,
            Height = 18,
            Padding = new Thickness(4, 0, 4, 0),
            CornerRadius = new CornerRadius(9),
            Background = Solid(WhatBarAccent),
            HorizontalAlignment = HorizontalAlignment.Right,
            Child = new TextBlock
            {
                Text = text,
                Foreground = Solid(Colors.White),
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
        return badge;
    }

    private static string Initials(string displayName)
    {
        var words = displayName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            return "?";
        }

        return words.Length == 1
            ? words[0][..1].ToUpperInvariant()
            : string.Concat(words[0][..1], words[1][..1]).ToUpperInvariant();
    }
}

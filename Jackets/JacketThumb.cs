using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Hwa.Jackets;

/// <summary>목록 한 줄의 자켓 칸. 화면에 들어올 때 그림을 부탁하고, 오기 전이나 없을 때는 음표를 보여 준다.</summary>
public sealed class JacketThumb : Border
{
    public static readonly StyledProperty<JacketRef?> JacketProperty =
        AvaloniaProperty.Register<JacketThumb, JacketRef?>(nameof(Jacket));

    private static readonly Transitions FadeIn = [new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(140) }];

    private readonly Image _image = new() { Stretch = Stretch.UniformToFill };
    private JacketLoader? _loader;

    protected override Type StyleKeyOverride => typeof(Border);

    public JacketThumb()
    {
        Classes.Add("jacket"); // 크기는 Styles/SongList.axaml이 정한다.
        ClipToBounds = true;
        CornerRadius = new CornerRadius(6);
        Background = new SolidColorBrush(Color.FromRgb(0x26, 0x2C, 0x39));
        Child = new Panel
        {
            Children =
            {
                new TextBlock
                {
                    Text = "♪",
                    FontSize = 20,
                    Foreground = new SolidColorBrush(Color.FromRgb(0x6B, 0x77, 0x8C)),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                },
                _image,
            },
        };
    }

    public JacketRef? Jacket
    {
        get => GetValue(JacketProperty);
        set => SetValue(JacketProperty, value);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _loader = JacketLoader.Current;
        if (_loader != null) _loader.Loaded += OnLoaded;
        Refresh();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_loader != null) _loader.Loaded -= OnLoaded;
        _loader = null;
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == JacketProperty) Refresh();
    }

    private void Refresh()
    {
        if (_loader == null) return; // 아직 화면에 없다.
        Bitmap? ready = null;
        bool known = Jacket is not { } key || _loader.TryGet(key, out ready);
        _image.Transitions = null;
        _image.Source = ready;
        _image.Opacity = ready == null ? 0 : 1;
        if (!known) _loader.Request(Jacket!);
    }

    private void OnLoaded(JacketRef key, Bitmap? bitmap)
    {
        if (bitmap == null || key != Jacket || ReferenceEquals(_image.Source, bitmap)) return;
        _image.Source = bitmap;
        _image.Transitions = FadeIn;
        _image.Opacity = 1;
    }
}

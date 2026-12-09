using System.Windows;
using System.Windows.Media.Animation;

namespace Rcb.App.Themes;

/// <summary>
/// 可指定控制点的三阶贝塞尔缓动函数，语义等价于 CSS 的
/// <c>cubic-bezier(x1, y1, x2, y2)</c>。
/// </summary>
/// <remarks>
/// WPF 自带的 <see cref="CubicEase"/> 只能调 <see cref="PowerEase.Power"/>，无法给出控制点，
/// 做不出 Apple 那套标准缓动。这里的求解方式与浏览器实现一致：
/// 先用牛顿迭代把时间轴上的 <c>x</c> 反解成曲线参数 <c>t</c>，再取 <c>y(t)</c>。
/// <para>
/// 默认控制点取 <c>(0.4, 0, 0.2, 1)</c>，即 Apple / Material 通用的 "标准缓动"，
/// 起步快、收尾极缓，是界面动效里最像"物理世界"的一条曲线。
/// </para>
/// <para>
/// 注意 WPF 的 <see cref="EasingMode"/> 只有 In / Out / InOut 三种取值，没有"原样"模式。
/// 因此本类把默认模式覆盖成 <see cref="EasingMode.EaseIn"/>——该模式下 WPF 直接把
/// <see cref="EaseInCore"/> 的结果当作输出，控制点不会被镜像。改设成 EaseOut 会得到
/// 该曲线的时间反演，通常不是想要的效果。
/// </para>
/// </remarks>
public sealed class CubicBezierEase : EasingFunctionBase
{
    static CubicBezierEase()
    {
        // EasingMode 的基类默认值是 EaseOut，会把曲线镜像一遍；这里改成 EaseIn 以拿到原样曲线
        EasingModeProperty.OverrideMetadata(
            typeof(CubicBezierEase),
            new UIPropertyMetadata(EasingMode.EaseIn));
    }

    /// <summary>第一个控制点的横坐标，取值 0~1。</summary>
    public static readonly DependencyProperty X1Property = DependencyProperty.Register(
        nameof(X1),
        typeof(double),
        typeof(CubicBezierEase),
        new PropertyMetadata(0.4));

    /// <summary>第一个控制点的纵坐标。</summary>
    public static readonly DependencyProperty Y1Property = DependencyProperty.Register(
        nameof(Y1),
        typeof(double),
        typeof(CubicBezierEase),
        new PropertyMetadata(0d));

    /// <summary>第二个控制点的横坐标，取值 0~1。</summary>
    public static readonly DependencyProperty X2Property = DependencyProperty.Register(
        nameof(X2),
        typeof(double),
        typeof(CubicBezierEase),
        new PropertyMetadata(0.2));

    /// <summary>第二个控制点的纵坐标。</summary>
    public static readonly DependencyProperty Y2Property = DependencyProperty.Register(
        nameof(Y2),
        typeof(double),
        typeof(CubicBezierEase),
        new PropertyMetadata(1d));

    /// <summary>第一个控制点的横坐标。</summary>
    public double X1
    {
        get => (double)GetValue(X1Property);
        set => SetValue(X1Property, value);
    }

    /// <summary>第一个控制点的纵坐标。</summary>
    public double Y1
    {
        get => (double)GetValue(Y1Property);
        set => SetValue(Y1Property, value);
    }

    /// <summary>第二个控制点的横坐标。</summary>
    public double X2
    {
        get => (double)GetValue(X2Property);
        set => SetValue(X2Property, value);
    }

    /// <summary>第二个控制点的纵坐标。</summary>
    public double Y2
    {
        get => (double)GetValue(Y2Property);
        set => SetValue(Y2Property, value);
    }

    /// <inheritdoc />
    protected override double EaseInCore(double normalizedTime)
    {
        if (normalizedTime <= 0)
        {
            return 0;
        }

        if (normalizedTime >= 1)
        {
            return 1;
        }

        var t = SolveParameterForX(normalizedTime);
        return Coordinate(t, Y1, Y2);
    }

    /// <inheritdoc />
    protected override Freezable CreateInstanceCore() => new CubicBezierEase();

    /// <summary>三次贝塞尔在参数 <paramref name="t"/> 处某一维的取值（端点固定在 0 与 1）。</summary>
    private static double Coordinate(double t, double c1, double c2)
    {
        var u = 1 - t;
        return (3 * u * u * t * c1) + (3 * u * t * t * c2) + (t * t * t);
    }

    /// <summary>三次贝塞尔某一维对参数 <paramref name="t"/> 的导数。</summary>
    private static double Derivative(double t, double c1, double c2)
    {
        var u = 1 - t;
        return (3 * u * u * c1) + (6 * u * t * (c2 - c1)) + (3 * t * t * (1 - c2));
    }

    /// <summary>由时间轴上的 x 反解曲线参数 t：牛顿迭代为主，二分兜底。</summary>
    private double SolveParameterForX(double x)
    {
        var x1 = X1;
        var x2 = X2;

        // 控制点横坐标退化时曲线在 x 方向是线性的，t 可直接取 x
        if (Math.Abs(x1) < 1e-6 && Math.Abs(x2 - 1) < 1e-6)
        {
            return x;
        }

        var t = x;
        for (var i = 0; i < 8; i++)
        {
            var error = Coordinate(t, x1, x2) - x;
            if (Math.Abs(error) < 1e-7)
            {
                return t;
            }

            var slope = Derivative(t, x1, x2);
            if (Math.Abs(slope) < 1e-6)
            {
                break;
            }

            t -= error / slope;
            if (t is < 0 or > 1)
            {
                break;
            }
        }

        // 牛顿迭代没收敛（曲线很陡或很平时）改用二分，必然收敛
        double low = 0, high = 1;
        t = x;
        for (var i = 0; i < 32; i++)
        {
            var value = Coordinate(t, x1, x2);
            if (Math.Abs(value - x) < 1e-7)
            {
                return t;
            }

            if (value < x)
            {
                low = t;
            }
            else
            {
                high = t;
            }

            t = (low + high) / 2;
        }

        return t;
    }
}
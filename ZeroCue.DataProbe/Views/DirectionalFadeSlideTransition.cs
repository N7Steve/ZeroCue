using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Media;
using Avalonia.Threading;
using ZeroCue.DataProbe.ViewModels;

namespace ZeroCue.DataProbe.Views;

/// <summary>
/// Page change of the remap dialog. The source picker is a vertical rail, so the next page
/// rises from below when moving down the rail and drops from above when moving up.
/// </summary>
public class DirectionalFadeSlideTransition : AvaloniaObject, IPageTransition
{
    public TimeSpan Duration { get; set; } = TimeSpan.FromMilliseconds(260);

    public double SlideDistance { get; set; } = 18;

    public Task Start(Visual? from, Visual? to, bool forward, CancellationToken cancellationToken)
    {
        if (Duration <= TimeSpan.Zero || MainViewModel.SuppressRemapInputTabTransition)
        {
            ResetVisual(from, null);
            ResetVisual(to, null);
            return Task.CompletedTask;
        }

        var direction = MainViewModel.RemapInputTabTransitionDirection >= 0 ? 1 : -1;
        var fromTransform = from?.RenderTransform;
        var toTransform = to?.RenderTransform;
        var fromSlide = from is null ? null : new TranslateTransform();
        var toSlide = to is null ? null : new TranslateTransform(0, SlideDistance * direction);

        if (from is not null)
        {
            from.Opacity = 1;
            from.RenderTransform = fromSlide;
        }

        if (to is not null)
        {
            to.Opacity = 0;
            to.RenderTransform = toSlide;
        }

        var start = DateTime.UtcNow;
        var completion = new TaskCompletionSource<object?>();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        CancellationTokenRegistration cancellationRegistration = default;

        void Complete()
        {
            timer.Stop();
            cancellationRegistration.Dispose();
            ResetVisual(from, fromTransform);
            ResetVisual(to, toTransform);
            completion.TrySetResult(null);
        }

        timer.Tick += (_, _) =>
        {
            if (cancellationToken.IsCancellationRequested)
            {
                Complete();
                return;
            }

            var elapsed = DateTime.UtcNow - start;
            var rawProgress = Math.Clamp(elapsed.TotalMilliseconds / Duration.TotalMilliseconds, 0, 1);
            var progress = EaseOutCubic(rawProgress);

            if (from is not null && fromSlide is not null)
            {
                from.Opacity = 1 - progress;
                fromSlide.Y = -SlideDistance * direction * progress;
            }

            if (to is not null && toSlide is not null)
            {
                to.Opacity = progress;
                toSlide.Y = SlideDistance * direction * (1 - progress);
            }

            if (rawProgress >= 1)
            {
                Complete();
            }
        };

        cancellationRegistration = cancellationToken.Register(Complete);
        timer.Start();

        return completion.Task;
    }

    private static double EaseOutCubic(double value)
    {
        var inverse = 1 - value;
        return 1 - (inverse * inverse * inverse);
    }

    private static void ResetVisual(Visual? visual, ITransform? transform)
    {
        if (visual is null)
        {
            return;
        }

        visual.Opacity = 1;
        visual.RenderTransform = transform;
    }
}

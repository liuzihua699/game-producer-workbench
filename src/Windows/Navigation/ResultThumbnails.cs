using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace GameProducerWorkbench;

// ProofAsync shares its worker with foreground previews and the state reader. Never
// queue a page of files. Pick one visible cover after scrolling or typing settles.
internal sealed class ResultThumbnails
{
    private sealed record Cover(Border Target, StudioProof File);
    private static readonly SemaphoreSlim Slot = new(1, 1);
    private readonly List<Cover> _pending = new();
    private readonly DeskSession _session;
    private readonly ScrollViewer _view;
    private readonly string _project;
    private readonly object _snapshot;
    private readonly DispatcherTimer _idle;
    private int _generation;
    private bool _busy;

    internal ResultThumbnails(DeskSession session, ScrollViewer view)
    {
        _session = session;
        _snapshot = session.State;
        _project = session.Studio.ActiveId;
        _view = view;
        _idle = new(DispatcherPriority.Background, view.Dispatcher) { Interval = TimeSpan.FromMilliseconds(100) };
        _idle.Tick += (_, _) => { _idle.Stop(); _ = LoadOne(); };
        view.Loaded += (_, _) => Schedule();
        view.Unloaded += (_, _) => Invalidate();
        view.ScrollChanged += (_, _) => Schedule();
        view.IsVisibleChanged += (_, _) =>
        {
            if (view.IsVisible) Schedule();
            else Invalidate();
        };
    }

    internal void Add(Border target, StudioProof file)
    {
        if (file.Ready && file.Image) _pending.Add(new(target, file));
    }

    private void Invalidate()
    {
        _idle.Stop();
        _generation++;
    }

    internal void Reset()
    {
        Invalidate();
        _pending.Clear();
    }

    private bool Current => _view.IsLoaded && _view.IsVisible && _session.Studio.CanRead
        && _session.Studio.ActiveId == _project && ReferenceEquals(_snapshot, _session.State);

    internal void Schedule()
    {
        if (_busy || _pending.Count == 0 || !Current) return;
        _idle.Stop();
        _idle.Start();
    }

    private bool InView(Cover cover)
    {
        var target = cover.Target;
        if (!target.IsVisible || !_view.IsAncestorOf(target) || target.ActualHeight <= 0) return false;
        var y = target.TranslatePoint(new Point(), _view).Y;
        return y < _view.ViewportHeight && y + target.ActualHeight > 0;
    }

    private async Task LoadOne()
    {
        if (_busy || !Current || _pending.FirstOrDefault(InView) is not { } cover) return;
        _busy = true;
        int generation = _generation;
        bool requested = false;
        bool Valid() => generation == _generation && Current && _view.IsAncestorOf(cover.Target);
        await Slot.WaitAsync();
        try
        {
            if (!Valid() || !InView(cover)) return;
            var file = cover.File;
            requested = true;
            var data = await _session.ProofAsync(file.Job.Id, file.Index);
            if (!Valid()) return;
            var bitmap = await Task.Run(() => Decode(data, file.Digest));
            if (!Valid() || bitmap == null) return;
            cover.Target.Background = new ImageBrush(bitmap) { Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(cover.Target, BitmapScalingMode.HighQuality);
            cover.Target.Child = null;
        }
        catch (Exception)
        {
            // A missing original or unsupported codec leaves the icon in place.
            // Only the explicit preview command reports a read error to the user.
        }
        finally
        {
            Slot.Release();
            if (requested && Valid()) _pending.Remove(cover);
            _busy = false;
            Schedule();
        }
    }

    private static BitmapSource? Decode(ProofData data, string digest)
    {
        // Re-check this card's digest too. An ordinal in a newer manifest can
        // be valid at the host and still identify a different original.
        if (data.Mime is not ("image/png" or "image/jpeg" or "image/webp")
            || data.Bytes.Length is 0 or > 32 * 1024 * 1024
            || !Convert.ToHexString(SHA256.HashData(data.Bytes)).Equals(digest, StringComparison.OrdinalIgnoreCase))
            return null;
        using var stream = new MemoryStream(data.Bytes, false);
        var header = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation |
            BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0];
        int w = header.PixelWidth, h = header.PixelHeight;
        if (w <= 0 || h <= 0 || w > 16384 || h > 16384 || (long)w * h > 32000000) return null;
        double scale = Math.Min(1, Math.Min(324.0 / w, 232.0 / h));
        stream.Position = 0;
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        image.StreamSource = stream;
        image.DecodePixelWidth = Math.Max(1, (int)(w * scale));
        image.DecodePixelHeight = Math.Max(1, (int)(h * scale));
        image.EndInit();
        // A BitmapImage can retain its StreamSource after OnLoad. Keep only
        // the reduced pixels and release the encoded original with this call.
        var pixels = new WriteableBitmap(image);
        pixels.Freeze();
        return pixels;
    }
}

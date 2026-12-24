using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

namespace Chomik;

internal sealed class ChomikWindow : Window
{
    private readonly AnimationPlayer player;
    private readonly Image image = new() { Stretch = Stretch.Fill, IsHitTestVisible = false };
    private readonly DispatcherTimer timer = new(DispatcherPriority.Render);
    private readonly DispatcherTimer moveTimer = new(DispatcherPriority.Input)
        { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly DispatcherTimer musicTimer = new(DispatcherPriority.Background)
        { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly FrameCache frameCache = new();
    private readonly CancellationTokenSource preloadCancellation = new();
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private const int MinimumFrameDelay = 60;
    private readonly Forms.NotifyIcon tray;
    private readonly Forms.ToolStripMenuItem musicItem;
    private readonly Forms.ToolStripMenuItem checkMusicItem;
    private readonly Drawing.Icon icon;
    private readonly string storage = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".chomik");
    private bool moving;
    private bool fileDrag;
    private bool capturing;
    private bool closed;
    private bool checkingAudio;
    private int soundSamples;
    private long lastSound;
    private long nextMediaAttempt;
    private IntPtr windowHandle;
    private Drawing.Point dragOffset;
    private Drawing.Point lastCursor;

    public ChomikWindow()
    {
        var animations = new Animations();
        player = new AnimationPlayer(animations);
        Width = Height = 256;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Title = "Chomik";
        Left = Math.Max(0, SystemParameters.WorkArea.Right - Width);
        Top = Math.Max(0, SystemParameters.WorkArea.Bottom - Height);
        Content = image;
        AllowDrop = true;
        SourceInitialized += (_, _) =>
        {
            windowHandle = new WindowInteropHelper(this).Handle;
            NativeWindow.HideFromAltTab(windowHandle);
        };
        Loaded += (_, _) => BringToFront();
        ContentRendered += (_, _) => BringToFront();

        PreviewMouseLeftButtonDown += StartMove;
        PreviewMouseLeftButtonUp += StopMove;
        LostMouseCapture += (_, _) => FinishMove();
        moveTimer.Tick += (_, _) => MoveCharacter();
        DragEnter += FileDragEnter;
        DragOver += FileDragOver;
        DragLeave += (_, _) => FinishFileDrag(false);
        Drop += ReceiveFiles;

        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Bring to front", null, (_, _) => BringToFront());
        menu.Items.Add("Screenshot", null, async (_, _) => await TakeScreenshot());
        musicItem = new Forms.ToolStripMenuItem("Music animation") { CheckOnClick = true };
        musicItem.Click += (_, _) =>
        {
            ApplyMusic(musicItem.Checked);
        };
        menu.Items.Add(musicItem);
        checkMusicItem = new Forms.ToolStripMenuItem("Check music") { CheckOnClick = true };
        checkMusicItem.CheckedChanged += (_, _) => ToggleMusicCheck();
        menu.Items.Add(checkMusicItem);
        menu.Items.Add("Open .chomik", null, (_, _) => OpenStorage());
        menu.Items.Add("Exit", null, (_, _) => Close());
        using (var iconStream = AssetResources.Open("chomik.ico"))
        using (var sourceIcon = new Drawing.Icon(iconStream))
            icon = (Drawing.Icon)sourceIcon.Clone();
        tray = new Forms.NotifyIcon { Icon = icon, Text = "Chomik", ContextMenuStrip = menu, Visible = true };
        tray.DoubleClick += (_, _) => BringToFront();

        timer.Tick += (_, _) => DrawFrame();
        musicTimer.Tick += async (_, _) => await CheckPlayback();
        Closed += (_, _) =>
        {
            closed = true;
            timer.Stop();
            moveTimer.Stop();
            musicTimer.Stop();
            preloadCancellation.Cancel();
            preloadCancellation.Dispose();
            tray.Visible = false;
            tray.Dispose();
            menu.Dispose();
            icon.Dispose();
        };
        DrawFrame();
        _ = WarmFrameCache(animations);
    }

    private async Task WarmFrameCache(Animations animations)
    {
        try
        {
            await frameCache.Preload(animations.FrameNames, preloadCancellation.Token);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
        }
    }

    private void DrawFrame()
    {
        timer.Stop();
        Frame frame = player.NextFrame();
        image.Source = frameCache.Get(frame.ResourceName);
        // Show every frame for its full duration, with longer idle pauses preserved.
        timer.Interval = TimeSpan.FromMilliseconds(Math.Max(MinimumFrameDelay, frame.Delay));
        timer.Start();
    }

    private void StartMove(object sender, MouseButtonEventArgs e)
    {
        if (fileDrag || capturing || moving ||
            !NativeWindow.GetWindowRect(windowHandle, out var rectangle))
            return;
        lastCursor = Forms.Cursor.Position;
        BringToFront();
        dragOffset = new Drawing.Point(lastCursor.X - rectangle.Left, lastCursor.Y - rectangle.Top);
        CaptureMouse();
        // A foreground application can deny mouse capture; poll the button in either case.
        moving = true;
        moveTimer.Start();
        player.BeginMove();
        DrawFrame();
        e.Handled = true;
    }

    private void BringToFront()
    {
        if (!closed && !capturing && windowHandle != IntPtr.Zero)
        {
            Topmost = true;
            NativeWindow.HideFromAltTab(windowHandle);
            NativeWindow.BringToFront(windowHandle);
        }
    }

    private void MoveCharacter()
    {
        if (!moving)
            return;
        if (!NativeWindow.IsPrimaryButtonDown())
        {
            FinishMove();
            return;
        }
        Drawing.Point cursor = Forms.Cursor.Position;
        if (cursor == lastCursor)
            return;
        lastCursor = cursor;
        NativeWindow.Move(windowHandle, cursor.X - dragOffset.X, cursor.Y - dragOffset.Y);
    }

    private void StopMove(object sender, MouseButtonEventArgs e)
    {
        FinishMove();
        e.Handled = true;
    }

    private void FinishMove()
    {
        if (!moving)
            return;
        moving = false;
        moveTimer.Stop();
        if (IsMouseCaptured)
            ReleaseMouseCapture();
        player.EndMove();
        DrawFrame();
    }

    private void ApplyMusic(bool enabled)
    {
        musicItem.Checked = enabled;
        if (player.SetMusic(enabled) && !capturing)
            DrawFrame();
    }

    private void ToggleMusicCheck()
    {
        bool enabled = checkMusicItem.Checked;
        soundSamples = 0;
        lastSound = 0;
        nextMediaAttempt = 0;
        musicItem.Enabled = !enabled;
        ApplyMusic(false);
        if (enabled)
            musicTimer.Start();
        else
            musicTimer.Stop();
    }

    private async Task CheckPlayback()
    {
        if (checkingAudio)
            return;
        checkingAudio = true;
        try
        {
            if (clock.ElapsedMilliseconds >= nextMediaAttempt)
            {
                bool? mediaPlaying = await Task.Run(MediaPlayback.IsPlaying);
                if (closed || !checkMusicItem.Checked)
                    return;
                if (mediaPlaying.HasValue)
                {
                    ApplyMusic(mediaPlaying.Value);
                    return;
                }
                nextMediaAttempt = clock.ElapsedMilliseconds + 5000;
            }

            float peak = await Task.Run(AudioPlayback.ReadPeak);
            if (closed || !checkMusicItem.Checked)
                return;
            long now = clock.ElapsedMilliseconds;
            if (peak > 0.003f)
            {
                if (now - lastSound > 1500)
                    soundSamples = 0;
                lastSound = now;
                soundSamples = Math.Min(soundSamples + 1, 4);
                if (soundSamples >= 4)
                    ApplyMusic(true);
            }
            else if (now - lastSound >= 2000)
            {
                soundSamples = 0;
                ApplyMusic(false);
            }
        }
        catch (Exception ex)
        {
            if (!closed && checkMusicItem.Checked)
            {
                checkMusicItem.Checked = false;
                Notify("Check music failed", ex.Message);
            }
        }
        finally
        {
            checkingAudio = false;
        }
    }

    private static string[] DraggedFiles(DragEventArgs e) =>
        e.Data.GetData(DataFormats.FileDrop) is string[] paths ? paths : Array.Empty<string>();

    private void FileDragEnter(object sender, DragEventArgs e)
    {
        FileDragOver(sender, e);
        if (e.Effects != DragDropEffects.Move || fileDrag)
            return;
        fileDrag = true;
        player.BeginFileDrag();
        DrawFrame();
    }

    private void FileDragOver(object sender, DragEventArgs e)
    {
        e.Effects = !capturing && !moving && e.AllowedEffects.HasFlag(DragDropEffects.Move)
            && DraggedFiles(e).Any(File.Exists) ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    private void FinishFileDrag(bool succeeded)
    {
        if (!fileDrag)
            return;
        fileDrag = false;
        player.EndFileDrag(succeeded);
    }

    private void ReceiveFiles(object sender, DragEventArgs e)
    {
        if (!fileDrag)
        {
            e.Effects = DragDropEffects.None;
            e.Handled = true;
            return;
        }

        var failures = new List<string>();
        int moved = 0;
        foreach (string path in DraggedFiles(e))
        {
            try
            {
                Storage.MoveFile(path, storage);
                moved++;
            }
            catch (Exception ex)
            {
                failures.Add($"{Path.GetFileName(path)}: {ex.Message}");
            }
        }
        FinishFileDrag(moved > 0);
        e.Effects = moved > 0 && failures.Count == 0 ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
        if (failures.Count > 0)
            Notify("File transfer", string.Join(Environment.NewLine, failures));
    }

    private async Task TakeScreenshot()
    {
        if (capturing || moving || fileDrag)
            return;
        capturing = true;
        timer.Stop();
        Hide();
        try
        {
            await Task.Delay(250);
            if (closed)
                return;
            var bounds = Forms.SystemInformation.VirtualScreen;
            using var bitmap = new Drawing.Bitmap(bounds.Width, bounds.Height);
            using var graphics = Drawing.Graphics.FromImage(bitmap);
            graphics.CopyFromScreen(bounds.Location, Drawing.Point.Empty, bounds.Size);
            string folder = Path.Combine(storage, "screenshots");
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, $"screenshot_{DateTime.Now:yyyy-MM-dd_HH-mm-ss-fff}.png");
            using (var file = new FileStream(path, FileMode.CreateNew))
                bitmap.Save(file, Drawing.Imaging.ImageFormat.Png);
            player.Screenshot();
            Notify("Screenshot", $"Saved to {path}");
        }
        catch (Exception ex)
        {
            Notify("Screenshot failed", ex.Message);
        }
        finally
        {
            capturing = false;
            if (!closed)
            {
                Show();
                BringToFront();
                DrawFrame();
            }
        }
    }

    private void OpenStorage()
    {
        try
        {
            Directory.CreateDirectory(storage);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(storage)
                { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Notify("Cannot open .chomik", ex.Message);
        }
    }

    private void Notify(string title, string text) =>
        tray.ShowBalloonTip(4000, title, text, Forms.ToolTipIcon.Info);
}

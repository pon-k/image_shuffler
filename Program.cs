using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace ImageShuffler;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}

public class MainForm : Form
{
    private readonly PictureBox _pictureBox;
    private readonly Label _statusLabel;
    private readonly Button _chooseFolderButton;
    private readonly Button _addFilesButton;
    private readonly Button _clearPlaylistButton;
    private readonly Button _shuffleButton;
    private readonly Button _previousButton;
    private readonly Button _nextButton;
    private readonly Button _slideshowButton;
    private readonly Button _fullscreenButton;
    private readonly ComboBox _slideshowIntervalComboBox;
    private readonly ComboBox _gifLoopCountComboBox;
    private readonly ComboBox _filterComboBox;
    private readonly FlowLayoutPanel _toolbar;
    private readonly FlowLayoutPanel _thumbnailStrip;
    private readonly Panel _viewerPanel;
    private readonly System.Windows.Forms.Timer _slideTimer;

    private bool _isPanning;
    private Point _lastPanPoint;
    private const int PanMoveThreshold = 2;

    private readonly List<string> _images = new();
    private readonly HashSet<string> _allSupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png",
        ".jpg",
        ".jpeg",
        ".bmp",
        ".gif",
        ".tif",
        ".tiff",
        ".webp",
    };

    private int _currentIndex = -1;
    private string _currentFolder = string.Empty;
    private bool _fullscreenMode;
    private double _zoomFactor = 1.0;
    private int _slideshowIntervalMs = 3000;
    private int _gifLoopCount = 1;

    public MainForm()
    {
        Text = "Image Shuffler";
        Width = 1100;
        Height = 900;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(32, 32, 36);
        ForeColor = Color.White;
        KeyPreview = true;
        AllowDrop = true;

        _viewerPanel = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.FromArgb(24, 24, 26),
            Padding = new Padding(10),
        };

        _pictureBox = new PictureBox
        {
            SizeMode = PictureBoxSizeMode.Zoom,
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = Color.FromArgb(18, 18, 22),
            Location = new Point(0, 0),
            Size = new Size(400, 300),
        };

        _thumbnailStrip = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            AutoScroll = true,
            Height = 150,
            Padding = new Padding(8),
            BackColor = Color.FromArgb(35, 35, 39),
            WrapContents = true,
        };

        _statusLabel = new Label
        {
            AutoSize = false,
            Height = 28,
            Dock = DockStyle.Top,
            TextAlign = ContentAlignment.MiddleCenter,
            Font = new Font("Segoe UI", 11F, FontStyle.Regular),
            ForeColor = Color.White,
            BackColor = Color.FromArgb(45, 45, 50),
            Padding = new Padding(0, 4, 0, 0),
        };

        _chooseFolderButton = new Button { Text = "Choose folder", Width = 170 };
        _addFilesButton = new Button { Text = "Add files", Width = 120 };
        _clearPlaylistButton = new Button { Text = "Clear playlist", Width = 150 };
        _shuffleButton = new Button { Text = "Shuffle (S)", Width = 140 };
        _previousButton = new Button { Text = "Previous (←)", Width = 150 };
        _nextButton = new Button { Text = "Next (→)", Width = 140 };
        _slideshowButton = new Button { Text = "Start slideshow (S)", Width = 190 };
        _fullscreenButton = new Button { Text = "Fullscreen (F11)", Width = 170 };
        _slideshowIntervalComboBox = new ComboBox
        {
            Width = 130,
            DropDownStyle = ComboBoxStyle.DropDownList,
            Items = { "1s", "2s", "3s", "5s", "8s", "10s", "15s" },
            SelectedIndex = 2,
            Tag = "Delay",
        };

        _gifLoopCountComboBox = new ComboBox
        {
            Width = 110,
            DropDownStyle = ComboBoxStyle.DropDownList,
            Items = { "1x", "2x", "3x", "5x", "10x" },
            SelectedIndex = 0,
            Tag = "GIF loops",
        };

        _filterComboBox = new ComboBox
        {
            Width = 140,
            DropDownStyle = ComboBoxStyle.DropDownList,
            Items = { "All", ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff", ".webp" },
            SelectedIndex = 0,
        };

        _chooseFolderButton.Click += OnChooseFolderClicked;
        _addFilesButton.Click += (_, _) => AddFilesToPlaylist();
        _clearPlaylistButton.Click += (_, _) => ClearPlaylist();
        _shuffleButton.Click += (_, _) => ShuffleCurrentSet();
        _previousButton.Click += (_, _) => GoToPrevious();
        _nextButton.Click += (_, _) => GoToNext();
        _slideshowButton.Click += (_, _) => ToggleSlideshow();
        _fullscreenButton.Click += (_, _) => ToggleFullscreen();
        _slideshowIntervalComboBox.SelectedIndexChanged += (_, _) => UpdateSlideshowInterval();
        _gifLoopCountComboBox.SelectedIndexChanged += (_, _) => UpdateGifLoopCount();
        _filterComboBox.SelectedIndexChanged += (_, _) => ApplyCurrentFilter();

        _slideTimer = new System.Windows.Forms.Timer { Interval = 3000 };
        _slideTimer.Tick += (_, _) => GoToNext();

        DragEnter += OnDragEnter;
        DragDrop += OnDragDrop;
        KeyDown += OnKeyDown;
        MouseWheel += OnMouseWheel;
        _pictureBox.MouseWheel += OnMouseWheel;
        Resize += (_, _) => CenterPictureBox();

        _toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = 70,
            Padding = new Padding(12),
            BackColor = Color.FromArgb(35, 35, 39),
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            AutoScroll = false,
        };

        _toolbar.Controls.Add(_chooseFolderButton);
        _toolbar.Controls.Add(_addFilesButton);
        _toolbar.Controls.Add(_clearPlaylistButton);
        _toolbar.Controls.Add(_shuffleButton);
        _toolbar.Controls.Add(_previousButton);
        _toolbar.Controls.Add(_nextButton);
        _toolbar.Controls.Add(_slideshowButton);
        _toolbar.Controls.Add(CreateLabeledControl("Delay", _slideshowIntervalComboBox));
        _toolbar.Controls.Add(CreateLabeledControl("GIF loops", _gifLoopCountComboBox));
        _toolbar.Controls.Add(_fullscreenButton);
        _toolbar.Controls.Add(_filterComboBox);

        _pictureBox.MouseDown += OnPictureBoxMouseDown;
        _pictureBox.MouseMove += OnPictureBoxMouseMove;
        _pictureBox.MouseUp += OnPictureBoxMouseUp;
        _pictureBox.MouseLeave += OnPictureBoxMouseLeave;

        _viewerPanel.Controls.Add(_pictureBox);
        Controls.Add(_statusLabel);
        Controls.Add(_toolbar);
        Controls.Add(_viewerPanel);
        Controls.Add(_thumbnailStrip);

        _statusLabel.Text = "Select a folder to load images.";
    }

    private Control CreateLabeledControl(string labelText, Control valueControl)
    {
        var container = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(0, 0, 4, 0),
            BackColor = Color.Transparent,
            Padding = new Padding(0, 0, 0, 0),
        };

        var label = new Label
        {
            Text = labelText,
            AutoSize = true,
            ForeColor = Color.FromArgb(220, 220, 225),
            Margin = new Padding(0, 7, 4, 0),
            Font = new Font("Segoe UI", 8.5F, FontStyle.Regular),
        };

        valueControl.Margin = new Padding(0, 0, 0, 0);
        container.Controls.Add(label);
        container.Controls.Add(valueControl);
        return container;
    }

    private void OnDragEnter(object? sender, DragEventArgs e)
    {
        if (e.Data?.GetDataPresent(DataFormats.FileDrop) == true)
        {
            e.Effect = DragDropEffects.Copy;
        }
    }

    private void OnDragDrop(object? sender, DragEventArgs e)
    {
        if (e.Data?.GetData(DataFormats.FileDrop) is not string[] droppedPaths || droppedPaths.Length == 0)
        {
            return;
        }

        var imageFiles = droppedPaths
            .Where(path => File.Exists(path) && IsSupportedImageFile(path))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (imageFiles.Count > 0)
        {
            foreach (var path in imageFiles)
            {
                if (!_images.Contains(path, StringComparer.OrdinalIgnoreCase))
                {
                    _images.Add(path);
                }
            }

            if (_currentIndex < 0)
            {
                _currentIndex = 0;
            }

            BuildThumbnailStrip();
            ShowCurrentImage();
            return;
        }

        var candidateFolders = droppedPaths
            .Where(path => Directory.Exists(path))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (candidateFolders.Count == 0)
        {
            return;
        }

        foreach (var folder in candidateFolders)
        {
            LoadFolder(folder);
        }
    }

    private void OnChooseFolderClicked(object? sender, EventArgs e)
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Select the folder containing the images to view.",
            ShowNewFolderButton = false,
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        LoadFolder(dialog.SelectedPath);
    }

    private void ApplyCurrentFilter()
    {
        if (_images.Count == 0)
        {
            return;
        }

        var selectedExtensions = GetSelectedExtensions();
        var filteredImages = _images
            .Where(path => selectedExtensions.Contains(Path.GetExtension(path)))
            .ToList();

        if (filteredImages.Count == 0)
        {
            ClearPlaylist();
            _statusLabel.Text = $"No {GetDisplayFilterText()} images are currently in the playlist.";
            return;
        }

        _images.Clear();
        _images.AddRange(filteredImages);

        if (_currentIndex < 0 || _currentIndex >= _images.Count)
        {
            _currentIndex = 0;
        }

        BuildThumbnailStrip();
        ShowCurrentImage();
    }

    private void LoadFolder(string folderPath, bool preserveShuffle = false)
    {
        if (!Directory.Exists(folderPath))
        {
            return;
        }

        _currentFolder = folderPath;
        var selectedExtensions = GetSelectedExtensions();
        var imageFiles = GetSupportedImageFiles(folderPath, selectedExtensions)
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (imageFiles.Count == 0)
        {
            _statusLabel.Text = $"No {GetDisplayFilterText()} images found in: {folderPath}";
            return;
        }

        var addedFiles = imageFiles
            .Where(path => !_images.Contains(path, StringComparer.OrdinalIgnoreCase))
            .ToList();

        if (addedFiles.Count == 0)
        {
            _statusLabel.Text = "All images from that folder are already in the current playlist.";
            return;
        }

        _images.AddRange(addedFiles);

        if (_currentIndex < 0)
        {
            _currentIndex = 0;
        }

        BuildThumbnailStrip();
        if (!preserveShuffle)
        {
            ShowCurrentImage();
        }
        else
        {
            RefreshThumbnailSelection();
        }
    }

    private void AddFilesToPlaylist()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Select image files to add to the playlist",
            Multiselect = true,
            Filter = "Image files|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff;*.webp",
            CheckFileExists = true,
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        var filesToAdd = dialog.FileNames
            .Where(IsSupportedImageFile)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (filesToAdd.Count == 0)
        {
            _statusLabel.Text = "No supported image files were selected.";
            return;
        }

        var added = filesToAdd
            .Where(path => !_images.Contains(path, StringComparer.OrdinalIgnoreCase))
            .ToList();

        if (added.Count == 0)
        {
            _statusLabel.Text = "The selected files are already in the current playlist.";
            return;
        }

        _images.AddRange(added);

        if (_currentIndex < 0)
        {
            _currentIndex = 0;
        }

        BuildThumbnailStrip();
        ShowCurrentImage();
    }

    private void ClearPlaylist()
    {
        if (_pictureBox.Image != null)
        {
            if (ImageAnimator.CanAnimate(_pictureBox.Image))
            {
                ImageAnimator.StopAnimate(_pictureBox.Image, OnFrameChanged);
            }

            var currentImage = _pictureBox.Image;
            _pictureBox.Image = null;
            currentImage.Dispose();
        }

        _images.Clear();
        _thumbnailStrip.Controls.Clear();
        _currentIndex = -1;
        _zoomFactor = 1.0;
        _slideTimer.Stop();
        _slideshowButton.Text = "Start slideshow (S)";
        _statusLabel.Text = "Playlist cleared. Select a folder or add files.";
    }

    private bool IsSupportedImageFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return false;
        }

        var extension = Path.GetExtension(path);
        return _allSupportedExtensions.Contains(extension);
    }

    private void BuildThumbnailStrip()
    {
        _thumbnailStrip.SuspendLayout();
        _thumbnailStrip.Controls.Clear();

        foreach (var path in _images)
        {
            var thumbnailBox = new PictureBox
            {
                Width = 120,
                Height = 90,
                SizeMode = PictureBoxSizeMode.Zoom,
                BorderStyle = BorderStyle.FixedSingle,
                Margin = new Padding(4),
                Cursor = Cursors.Hand,
                Tag = path,
            };

            try
            {
                using var sourceImage = Image.FromFile(path);
                var thumbnail = sourceImage.GetThumbnailImage(120, 90, () => false, IntPtr.Zero);
                thumbnailBox.Image = thumbnail;
            }
            catch
            {
                thumbnailBox.BackColor = Color.FromArgb(50, 50, 54);
                thumbnailBox.Image = null;
            }

            thumbnailBox.Click += (_, _) =>
            {
                var selectedPath = thumbnailBox.Tag as string;
                if (selectedPath is null)
                {
                    return;
                }

                var index = _images.IndexOf(selectedPath);
                if (index >= 0)
                {
                    _currentIndex = index;
                    ShowCurrentImage();
                }
            };

            _thumbnailStrip.Controls.Add(thumbnailBox);
        }

        _thumbnailStrip.ResumeLayout();
        RefreshThumbnailSelection();
    }

    private void UpdateSlideshowInterval()
    {
        if (!int.TryParse(_slideshowIntervalComboBox.SelectedItem?.ToString()?.Replace("s", string.Empty), out var seconds))
        {
            _slideshowIntervalMs = 3000;
        }
        else
        {
            _slideshowIntervalMs = seconds * 1000;
        }

        if (_slideTimer.Enabled)
        {
            _slideTimer.Interval = GetCurrentSlideshowIntervalForImage();
        }
    }

    private void UpdateGifLoopCount()
    {
        if (!int.TryParse(_gifLoopCountComboBox.SelectedItem?.ToString()?.Replace("x", string.Empty), out var loopCount) || loopCount <= 0)
        {
            _gifLoopCount = 1;
        }
        else
        {
            _gifLoopCount = loopCount;
        }

        if (_slideTimer.Enabled)
        {
            _slideTimer.Interval = GetCurrentSlideshowIntervalForImage();
        }
    }

    private int GetCurrentSlideshowIntervalForImage()
    {
        if (_pictureBox.Image == null)
        {
            return _slideshowIntervalMs;
        }

        if (IsGifImage(_pictureBox.Image))
        {
            var gifDuration = GetGifLoopDurationMilliseconds(_pictureBox.Image);
            return Math.Max(100, gifDuration * Math.Max(1, _gifLoopCount));
        }

        return _slideshowIntervalMs;
    }

    private const int PropertyTagFrameDelay = 0x5100;

    private static bool IsGifImage(Image image)
    {
        return image.RawFormat.Equals(ImageFormat.Gif);
    }

    private static int GetGifLoopDurationMilliseconds(Image image)
    {
        try
        {
            var frameDimension = new FrameDimension(image.FrameDimensionsList[0]);
            var frameCount = image.GetFrameCount(frameDimension);
            if (frameCount <= 1)
            {
                return 3000;
            }

            var totalDelay = 0;
            for (var frameIndex = 0; frameIndex < frameCount; frameIndex++)
            {
                image.SelectActiveFrame(frameDimension, frameIndex);
                var propertyItem = image.GetPropertyItem((int)PropertyTagFrameDelay);
                if (propertyItem == null || propertyItem.Value == null)
                {
                    continue;
                }

                var delay = BitConverter.ToInt32(propertyItem.Value, 0);
                if (delay > 0)
                {
                    totalDelay += delay;
                }
            }

            return Math.Max(100, totalDelay * 10);
        }
        catch
        {
            return 3000;
        }
    }

    private void ToggleSlideshow()
    {
        if (_images.Count == 0)
        {
            return;
        }

        if (_slideTimer.Enabled)
        {
            _slideTimer.Stop();
            _slideshowButton.Text = "Start slideshow (S)";
            _statusLabel.Text = $"Slideshow stopped • {_currentIndex + 1} / {_images.Count}";
            return;
        }

        _slideTimer.Interval = GetCurrentSlideshowIntervalForImage();
        _slideTimer.Start();
        _slideshowButton.Text = "Stop slideshow (S)";
        _statusLabel.Text = $"Slideshow running • {_currentIndex + 1} / {_images.Count}";
    }

    private void ToggleFullscreen()
    {
        _fullscreenMode = !_fullscreenMode;

        if (_fullscreenMode)
        {
            _toolbar.Visible = false;
            _thumbnailStrip.Visible = false;
            _statusLabel.Visible = false;
            WindowState = FormWindowState.Maximized;
            FormBorderStyle = FormBorderStyle.None;
            TopMost = true;
            _fullscreenButton.Text = "Exit fullscreen (F11)";
        }
        else
        {
            _toolbar.Visible = true;
            _thumbnailStrip.Visible = true;
            _statusLabel.Visible = true;
            WindowState = FormWindowState.Normal;
            FormBorderStyle = FormBorderStyle.Sizable;
            TopMost = false;
            _fullscreenButton.Text = "Fullscreen (F11)";
        }

        CenterPictureBox();
    }

    private void ZoomIn()
    {
        _zoomFactor = Math.Min(_zoomFactor + 0.10, 4.0);
        ApplyZoom();
    }

    private void ZoomOut()
    {
        _zoomFactor = Math.Max(_zoomFactor - 0.10, 0.25);
        ApplyZoom();
    }

    private void ResetZoom()
    {
        _zoomFactor = 1.0;
        ApplyZoom();
    }

    private void ApplyZoom()
    {
        if (_pictureBox.Image == null)
        {
            return;
        }

        var imageSize = _pictureBox.Image.Size;
        var newWidth = Math.Max(1, (int)Math.Round(imageSize.Width * _zoomFactor));
        var newHeight = Math.Max(1, (int)Math.Round(imageSize.Height * _zoomFactor));

        _pictureBox.Size = new Size(newWidth, newHeight);
        CenterPictureBox();
    }

    private void ApplyZoomAroundPoint(Point zoomOrigin)
    {
        if (_pictureBox.Image == null)
        {
            return;
        }

        var oldWidth = _pictureBox.Width;
        var oldHeight = _pictureBox.Height;
        var newWidth = Math.Max(1, (int)Math.Round(_pictureBox.Image.Size.Width * _zoomFactor));
        var newHeight = Math.Max(1, (int)Math.Round(_pictureBox.Image.Size.Height * _zoomFactor));

        var zoomX = zoomOrigin.X;
        var zoomY = zoomOrigin.Y;

        var newLeft = _pictureBox.Left + zoomX - (zoomX * newWidth / (double)oldWidth);
        var newTop = _pictureBox.Top + zoomY - (zoomY * newHeight / (double)oldHeight);

        _pictureBox.Size = new Size(newWidth, newHeight);
        _pictureBox.Location = new Point((int)Math.Round(newLeft), (int)Math.Round(newTop));
        ClampPictureBoxPosition();
    }

    private void ClampPictureBoxPosition()
    {
        var viewportWidth = _viewerPanel.ClientSize.Width;
        var viewportHeight = _viewerPanel.ClientSize.Height;

        var minX = _pictureBox.Width >= viewportWidth ? viewportWidth - _pictureBox.Width : (viewportWidth - _pictureBox.Width) / 2;
        var maxX = _pictureBox.Width >= viewportWidth ? 0 : (viewportWidth - _pictureBox.Width) / 2;
        var minY = _pictureBox.Height >= viewportHeight ? viewportHeight - _pictureBox.Height : (viewportHeight - _pictureBox.Height) / 2;
        var maxY = _pictureBox.Height >= viewportHeight ? 0 : (viewportHeight - _pictureBox.Height) / 2;

        _pictureBox.Left = Math.Max(minX, Math.Min(maxX, _pictureBox.Left));
        _pictureBox.Top = Math.Max(minY, Math.Min(maxY, _pictureBox.Top));
    }

    private void CenterPictureBox()
    {
        if (_pictureBox.Image == null)
        {
            return;
        }

        var parentWidth = _viewerPanel.ClientSize.Width;
        var parentHeight = _viewerPanel.ClientSize.Height;
        var x = Math.Max(0, (parentWidth - _pictureBox.Width) / 2);
        var y = Math.Max(0, (parentHeight - _pictureBox.Height) / 2) + 10;
        _pictureBox.Location = new Point(x, y);
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Space)
        {
            e.Handled = true;
            GoToNext();
            return;
        }

        if (e.KeyCode == Keys.Left)
        {
            e.Handled = true;
            GoToPrevious();
            return;
        }

        if (e.KeyCode == Keys.F11)
        {
            e.Handled = true;
            ToggleFullscreen();
            return;
        }

        if (e.KeyCode == Keys.Escape && _fullscreenMode)
        {
            e.Handled = true;
            ToggleFullscreen();
            return;
        }

        if (e.KeyCode == Keys.S)
        {
            e.Handled = true;
            ToggleSlideshow();
        }
    }

    private void SetPictureBoxPositionToCenter()
    {
        if (_pictureBox.Image == null)
        {
            return;
        }

        var parentWidth = _viewerPanel.ClientSize.Width;
        var parentHeight = _viewerPanel.ClientSize.Height;
        _pictureBox.Left = Math.Max(0, (parentWidth - _pictureBox.Width) / 2);
        _pictureBox.Top = Math.Max(0, (parentHeight - _pictureBox.Height) / 2) + 10;
    }

    private void OnPictureBoxMouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && CanPanImage())
        {
            _isPanning = true;
            _lastPanPoint = e.Location;
            _pictureBox.Cursor = Cursors.SizeAll;
        }
    }

    private void OnPictureBoxMouseMove(object? sender, MouseEventArgs e)
    {
        if (!_isPanning || e.Button != MouseButtons.Left)
        {
            return;
        }

        var deltaX = e.Location.X - _lastPanPoint.X;
        var deltaY = e.Location.Y - _lastPanPoint.Y;

        if (Math.Abs(deltaX) < PanMoveThreshold && Math.Abs(deltaY) < PanMoveThreshold)
        {
            return;
        }

        _lastPanPoint = e.Location;

        var proposedX = _pictureBox.Left + deltaX;
        var proposedY = _pictureBox.Top + deltaY;

        var viewportWidth = _viewerPanel.ClientSize.Width;
        var viewportHeight = _viewerPanel.ClientSize.Height;

        var minX = _pictureBox.Width >= viewportWidth ? viewportWidth - _pictureBox.Width : (viewportWidth - _pictureBox.Width) / 2;
        var maxX = _pictureBox.Width >= viewportWidth ? 0 : (viewportWidth - _pictureBox.Width) / 2;
        var minY = _pictureBox.Height >= viewportHeight ? viewportHeight - _pictureBox.Height : (viewportHeight - _pictureBox.Height) / 2;
        var maxY = _pictureBox.Height >= viewportHeight ? 0 : (viewportHeight - _pictureBox.Height) / 2;

        _pictureBox.Left = Math.Max(minX, Math.Min(maxX, proposedX));
        _pictureBox.Top = Math.Max(minY, Math.Min(maxY, proposedY));
    }

    private void OnPictureBoxMouseUp(object? sender, MouseEventArgs e)
    {
        if (_isPanning)
        {
            _isPanning = false;
            _pictureBox.Cursor = Cursors.Default;
        }
    }

    private void OnPictureBoxMouseLeave(object? sender, EventArgs e)
    {
        if (_isPanning)
        {
            _isPanning = false;
            _pictureBox.Cursor = Cursors.Default;
        }
    }

    private bool CanPanImage()
    {
        if (_pictureBox.Image == null)
        {
            return false;
        }

        var viewportWidth = _viewerPanel.ClientSize.Width;
        var viewportHeight = _viewerPanel.ClientSize.Height;

        return _pictureBox.Width > viewportWidth + 2 || _pictureBox.Height > viewportHeight + 2;
    }

    private void OnMouseWheel(object? sender, MouseEventArgs e)
    {
        if (_pictureBox.Image is null)
        {
            return;
        }

        var previousZoom = _zoomFactor;

        if (e.Delta > 0)
        {
            _zoomFactor = Math.Min(_zoomFactor + 0.10, 4.0);
        }
        else if (e.Delta < 0)
        {
            _zoomFactor = Math.Max(_zoomFactor - 0.10, 0.25);
        }
        else
        {
            return;
        }

        if (Math.Abs(_zoomFactor - previousZoom) < 0.0001)
        {
            return;
        }

        ApplyZoomAroundPoint(e.Location);
    }

    private void ShuffleCurrentSet()
    {
        if (_images.Count == 0)
        {
            return;
        }

        var random = new Random();
        for (var i = _images.Count - 1; i > 0; i--)
        {
            var swapIndex = random.Next(0, i + 1);
            (_images[i], _images[swapIndex]) = (_images[swapIndex], _images[i]);
        }

        _currentIndex = 0;
        ShowCurrentImage();
    }

    private void GoToPrevious()
    {
        if (_images.Count == 0)
        {
            return;
        }

        _currentIndex = _currentIndex <= 0 ? _images.Count - 1 : _currentIndex - 1;
        ShowCurrentImage();
    }

    private void GoToNext()
    {
        if (_images.Count == 0)
        {
            return;
        }

        _currentIndex = (_currentIndex + 1) % _images.Count;
        ShowCurrentImage();
    }

    private void ShowCurrentImage()
    {
        if (_images.Count == 0 || _currentIndex < 0 || _currentIndex >= _images.Count)
        {
            return;
        }

        var path = _images[_currentIndex];
        var image = Image.FromFile(path);

        if (_pictureBox.Image != null)
        {
            if (ImageAnimator.CanAnimate(_pictureBox.Image))
            {
                ImageAnimator.StopAnimate(_pictureBox.Image, OnFrameChanged);
            }

            var previousImage = _pictureBox.Image;
            _pictureBox.Image = null;
            previousImage.Dispose();
        }

        _pictureBox.Image = image;
        _zoomFactor = CalculateFitZoomFactor(image.Size);

        if (ImageAnimator.CanAnimate(image))
        {
            ImageAnimator.Animate(image, OnFrameChanged);
        }

        if (_slideTimer.Enabled)
        {
            _slideTimer.Interval = GetCurrentSlideshowIntervalForImage();
        }

        ApplyZoom();
        SetPictureBoxPositionToCenter();
        RefreshThumbnailSelection();

        _statusLabel.Text = $"{_currentIndex + 1} / {_images.Count}  •  {Path.GetFileName(path)}";
    }

    private double CalculateFitZoomFactor(Size imageSize)
    {
        if (_pictureBox == null)
        {
            return 1.0;
        }

        var viewportWidth = _viewerPanel.ClientSize.Width - 20;
        var viewportHeight = _viewerPanel.ClientSize.Height - 20;

        if (viewportWidth <= 0 || viewportHeight <= 0)
        {
            return 1.0;
        }

        var scaleWidth = (double)viewportWidth / imageSize.Width;
        var scaleHeight = (double)viewportHeight / imageSize.Height;
        var fitScale = Math.Min(scaleWidth, scaleHeight);

        return Math.Min(1.0, Math.Max(0.25, fitScale));
    }

    private void RefreshThumbnailSelection()
    {
        foreach (Control control in _thumbnailStrip.Controls)
        {
            if (control is not PictureBox thumbnailBox)
            {
                continue;
            }

            var selectedPath = thumbnailBox.Tag as string;
            var isCurrent = selectedPath is not null && _currentIndex >= 0 && _images[_currentIndex] == selectedPath;
            thumbnailBox.BorderStyle = isCurrent ? BorderStyle.Fixed3D : BorderStyle.FixedSingle;
            thumbnailBox.BackColor = isCurrent ? Color.FromArgb(70, 110, 220) : Color.FromArgb(35, 35, 39);
        }
    }

    private void OnFrameChanged(object? sender, EventArgs e)
    {
        if (!IsDisposed)
        {
            _pictureBox.Invalidate();
        }
    }

    private HashSet<string> GetSelectedExtensions()
    {
        var selectedValue = _filterComboBox.SelectedItem?.ToString();

        if (string.IsNullOrWhiteSpace(selectedValue) || selectedValue == "All")
        {
            return new HashSet<string>(_allSupportedExtensions, StringComparer.OrdinalIgnoreCase);
        }

        return new HashSet<string>(StringComparer.OrdinalIgnoreCase) { selectedValue };
    }

    private string GetDisplayFilterText()
    {
        var selectedValue = _filterComboBox.SelectedItem?.ToString();
        return string.IsNullOrWhiteSpace(selectedValue) || selectedValue == "All" ? "supported" : selectedValue;
    }

    private static List<string> GetSupportedImageFiles(string directory, HashSet<string> allowedExtensions)
    {
        return Directory
            .EnumerateFiles(directory, "*.*", SearchOption.AllDirectories)
            .Where(path => allowedExtensions.Contains(Path.GetExtension(path)))
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}

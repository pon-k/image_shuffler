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
    private readonly BufferedPictureBox _pictureBox;
    private readonly Label _statusLabel;
    private readonly MenuStrip _mainMenuStrip;
    private readonly ToolStripMenuItem _fileMenu;
    private readonly ToolStripMenuItem _chooseFolderMenuItem;
    private readonly ToolStripMenuItem _addFilesMenuItem;
    private readonly ToolStripMenuItem _editMenu;
    private readonly ToolStripMenuItem _viewMenu;
    private readonly ToolStripMenuItem _fullscreenMenuItem;
    private readonly ToolStripButton _clearPlaylistButton;
    private readonly ToolStripButton _previousButton;
    private readonly ToolStripButton _nextButton;
    private readonly ToolStripButton _slideshowButton;
    private readonly ToolStripComboBox _slideshowIntervalComboBox;
    private readonly ToolStripComboBox _gifLoopCountComboBox;
    private readonly ToolStripComboBox _filterComboBox;
    private readonly ToolStrip _toolbar;
    private readonly FlowLayoutPanel _thumbnailStrip;
    private readonly BufferedPanel _viewerPanel;
    private readonly System.Windows.Forms.Timer _slideTimer;

    private bool _isPanning;
    private Point _lastPanPoint;
    private const int PanMoveThreshold = 2;
    private const int FullscreenMenuStripHeight = 30;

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
    private Rectangle _normalWindowBounds;
    private double _zoomFactor = 1.0;
    private double _lastFitZoomFactor = 1.0;
    private bool _hasInitializedZoom = false;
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
        _normalWindowBounds = new Rectangle(Location, Size);

        _viewerPanel = new BufferedPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.FromArgb(24, 24, 26),
            Padding = new Padding(10),
        };

        _pictureBox = new BufferedPictureBox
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

        _clearPlaylistButton = new ToolStripButton("Clear playlist") { AutoSize = true };
        _previousButton = new ToolStripButton("Previous (←)") { AutoSize = true };
        _nextButton = new ToolStripButton("Next (→)") { AutoSize = true };
        _slideshowButton = new ToolStripButton("Start slideshow (S)") { AutoSize = true };
        _slideshowIntervalComboBox = new ToolStripComboBox
        {
            Width = 130,
            DropDownStyle = ComboBoxStyle.DropDownList,
            AutoCompleteSource = AutoCompleteSource.None,
            Tag = "Delay",
        };
        _slideshowIntervalComboBox.ComboBox.ForeColor = Color.White;
        _slideshowIntervalComboBox.ComboBox.BackColor = Color.FromArgb(24, 25, 28);
        _slideshowIntervalComboBox.Items.AddRange(new object[] { "1s", "2s", "3s", "5s", "8s", "10s", "15s" });
        _slideshowIntervalComboBox.SelectedIndex = 2;

        _gifLoopCountComboBox = new ToolStripComboBox
        {
            Width = 110,
            DropDownStyle = ComboBoxStyle.DropDownList,
            AutoCompleteSource = AutoCompleteSource.None,
            Tag = "GIF loops",
        };
        _gifLoopCountComboBox.ComboBox.ForeColor = Color.White;
        _gifLoopCountComboBox.ComboBox.BackColor = Color.FromArgb(24, 25, 28);
        _gifLoopCountComboBox.Items.AddRange(new object[] { "1x", "2x", "3x", "5x", "10x" });
        _gifLoopCountComboBox.SelectedIndex = 0;

        _filterComboBox = new ToolStripComboBox
        {
            Width = 140,
            DropDownStyle = ComboBoxStyle.DropDownList,
            AutoCompleteSource = AutoCompleteSource.None,
        };
        _filterComboBox.ComboBox.ForeColor = Color.White;
        _filterComboBox.ComboBox.BackColor = Color.FromArgb(24, 25, 28);
        _filterComboBox.Items.AddRange(new object[] { "All", ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff", ".webp" });
        _filterComboBox.SelectedIndex = 0;

        _chooseFolderMenuItem = new ToolStripMenuItem("Add folder...");
        _addFilesMenuItem = new ToolStripMenuItem("Add files...");
        _fileMenu = new ToolStripMenuItem("File");
        _fileMenu.DropDownItems.Add(_chooseFolderMenuItem);
        _fileMenu.DropDownItems.Add(_addFilesMenuItem);

        var intervalOptions = new[] { "1s", "2s", "3s", "5s", "8s", "10s", "15s" };
        var gifLoopOptions = new[] { "1x", "2x", "3x", "5x", "10x" };

        _editMenu = new ToolStripMenuItem("Edit");

        var slideshowIntervalMenuItem = new ToolStripMenuItem("Set interval");
        foreach (var option in intervalOptions)
        {
            var intervalItem = new ToolStripMenuItem(option)
            {
                CheckOnClick = true,
            };
            intervalItem.Checked = string.Equals(_slideshowIntervalComboBox.SelectedItem?.ToString(), option, StringComparison.OrdinalIgnoreCase);
            intervalItem.Click += (_, _) =>
            {
                _slideshowIntervalComboBox.SelectedItem = option;
                foreach (ToolStripItem child in slideshowIntervalMenuItem.DropDownItems)
                {
                    if (child is ToolStripMenuItem menuItem)
                    {
                        menuItem.Checked = string.Equals(menuItem.Text, option, StringComparison.OrdinalIgnoreCase);
                    }
                }
                UpdateSlideshowInterval();
            };
            slideshowIntervalMenuItem.DropDownItems.Add(intervalItem);
        }

        var gifLoopMenuItem = new ToolStripMenuItem("Set GIF loop");
        foreach (var option in gifLoopOptions)
        {
            var gifItem = new ToolStripMenuItem(option)
            {
                CheckOnClick = true,
            };
            gifItem.Checked = string.Equals(_gifLoopCountComboBox.SelectedItem?.ToString(), option, StringComparison.OrdinalIgnoreCase);
            gifItem.Click += (_, _) =>
            {
                _gifLoopCountComboBox.SelectedItem = option;
                foreach (ToolStripItem child in gifLoopMenuItem.DropDownItems)
                {
                    if (child is ToolStripMenuItem menuItem)
                    {
                        menuItem.Checked = string.Equals(menuItem.Text, option, StringComparison.OrdinalIgnoreCase);
                    }
                }
                UpdateGifLoopCount();
            };
            gifLoopMenuItem.DropDownItems.Add(gifItem);
        }

        _editMenu.DropDownItems.Add(slideshowIntervalMenuItem);
        _editMenu.DropDownItems.Add(gifLoopMenuItem);

        _fullscreenMenuItem = new ToolStripMenuItem("Fullscreen (F11)");
        _viewMenu = new ToolStripMenuItem("View");
        _viewMenu.DropDownItems.Add(_fullscreenMenuItem);

        _mainMenuStrip = new MenuStrip
        {
            Dock = DockStyle.Top,
            BackColor = Color.FromArgb(35, 35, 39),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 10F, FontStyle.Regular),
            Renderer = new DarkToolStripRenderer(),
            GripMargin = new Padding(0),
            Padding = new Padding(8, 2, 8, 2),
            Height = FullscreenMenuStripHeight,
        };
        _mainMenuStrip.Items.Add(_fileMenu);
        _mainMenuStrip.Items.Add(_editMenu);
        _mainMenuStrip.Items.Add(_viewMenu);

        _chooseFolderMenuItem.Click += OnChooseFolderClicked;
        _addFilesMenuItem.Click += (_, _) => AddFilesToPlaylist();
        _clearPlaylistButton.Click += (_, _) => ClearPlaylist();
        _previousButton.Click += (_, _) => GoToPrevious();
        _nextButton.Click += (_, _) => GoToNext();
        _slideshowButton.Click += (_, _) => ToggleSlideshow();
        _fullscreenMenuItem.Click += (_, _) => ToggleFullscreen();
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

        _toolbar = new ToolStrip
        {
            Dock = DockStyle.Bottom,
            AutoSize = true,
            GripStyle = ToolStripGripStyle.Hidden,
            BackColor = Color.FromArgb(35, 35, 39),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 10F, FontStyle.Regular),
            Renderer = new DarkToolStripRenderer(),
            Stretch = true,
            Padding = new Padding(8, 4, 8, 4),
        };

        _clearPlaylistButton.BackColor = Color.FromArgb(52, 57, 64);
        _clearPlaylistButton.ForeColor = Color.White;
        _clearPlaylistButton.Margin = new Padding(2, 2, 4, 2);
        _previousButton.BackColor = Color.FromArgb(52, 57, 64);
        _previousButton.ForeColor = Color.White;
        _previousButton.Margin = new Padding(2, 2, 4, 2);
        _nextButton.BackColor = Color.FromArgb(52, 57, 64);
        _nextButton.ForeColor = Color.White;
        _nextButton.Margin = new Padding(2, 2, 4, 2);
        _slideshowButton.BackColor = Color.FromArgb(76, 95, 170);
        _slideshowButton.ForeColor = Color.White;
        _slideshowButton.Margin = new Padding(2, 2, 6, 2);

        _filterComboBox.BackColor = Color.FromArgb(24, 25, 28);
        _filterComboBox.ForeColor = Color.White;
        _filterComboBox.Margin = new Padding(6, 2, 0, 2);

        _toolbar.Items.Add(_clearPlaylistButton);
        _toolbar.Items.Add(_previousButton);
        _toolbar.Items.Add(_nextButton);
        _toolbar.Items.Add(_slideshowButton);
        _toolbar.Items.Add(new ToolStripSeparator());
        _toolbar.Items.Add(_filterComboBox);

        _pictureBox.MouseDown += OnPictureBoxMouseDown;
        _pictureBox.MouseMove += OnPictureBoxMouseMove;
        _pictureBox.MouseUp += OnPictureBoxMouseUp;
        _pictureBox.MouseLeave += OnPictureBoxMouseLeave;

        _viewerPanel.Controls.Add(_pictureBox);
        Controls.Add(_statusLabel);
        Controls.Add(_mainMenuStrip);
        Controls.Add(_viewerPanel);
        Controls.Add(_thumbnailStrip);
        Controls.Add(_toolbar);
        Shown += (_, _) => CenterPictureBox();

        _statusLabel.Text = "Select File > Add or Drag and Drop Images.";
        CenterPictureBox();
    }

    private sealed class BufferedPanel : Panel
    {
        public BufferedPanel()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw,
                     true);
        }
    }

    private sealed class BufferedPictureBox : PictureBox
    {
        public BufferedPictureBox()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw,
                     true);
        }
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
        _lastFitZoomFactor = 1.0;
        _hasInitializedZoom = false;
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
            var thumbnailContainer = new Panel
            {
                Width = 120,
                Height = 90,
                Margin = new Padding(4),
                BorderStyle = BorderStyle.None,
                Tag = path,
            };

            var thumbnailBox = new PictureBox
            {
                Width = 120,
                Height = 90,
                SizeMode = PictureBoxSizeMode.Normal,
                BorderStyle = BorderStyle.FixedSingle,
                Cursor = Cursors.Hand,
                Tag = path,
                Dock = DockStyle.Fill,
            };

            try
            {
                using var sourceImage = Image.FromFile(path);
                thumbnailBox.Image = CreateThumbnailPreservingAspect(sourceImage, 120, 90);
            }
            catch
            {
                thumbnailBox.BackColor = Color.FromArgb(50, 50, 54);
                thumbnailBox.Image = null;
            }

            var removeButton = new Button
            {
                Text = "×",
                Width = 18,
                Height = 18,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.Transparent,
                ForeColor = Color.FromArgb(145, 145, 150),
                Font = new Font("Segoe UI", 13F, FontStyle.Regular),
                TextAlign = ContentAlignment.MiddleCenter,
                Cursor = Cursors.Hand,
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Location = new Point(96, 2),
                Visible = true,
                Tag = path,
                FlatAppearance =
                {
                    BorderSize = 0,
                    BorderColor = Color.FromArgb(0, 0, 0, 0),
                    MouseOverBackColor = Color.FromArgb(20, 255, 255, 255),
                    MouseDownBackColor = Color.FromArgb(12, 255, 255, 255),
                },
            };

            thumbnailContainer.Controls.Add(thumbnailBox);
            thumbnailContainer.Controls.Add(removeButton);
            thumbnailContainer.Controls.SetChildIndex(removeButton, 0);
            removeButton.BringToFront();
            thumbnailBox.SendToBack();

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

            removeButton.Click += (_, _) =>
            {
                if (removeButton.Tag is string selectedPath)
                {
                    RemoveImageFromPlaylist(selectedPath);
                }
            };

            _thumbnailStrip.Controls.Add(thumbnailContainer);
        }

        _thumbnailStrip.ResumeLayout();
        RefreshThumbnailSelection();
    }

    private void RemoveImageFromPlaylist(string path)
    {
        var index = _images.FindIndex(item => string.Equals(item, path, StringComparison.OrdinalIgnoreCase));
        if (index < 0)
        {
            return;
        }

        _images.RemoveAt(index);

        if (_images.Count == 0)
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

            _currentIndex = -1;
            _zoomFactor = 1.0;
            _lastFitZoomFactor = 1.0;
            _hasInitializedZoom = false;
            _slideTimer.Stop();
            _slideshowButton.Text = "Start slideshow (S)";
            _statusLabel.Text = "Playlist empty. Select a folder or add files.";
            _thumbnailStrip.Controls.Clear();
            return;
        }

        if (_currentIndex >= index)
        {
            _currentIndex = Math.Min(index, _images.Count - 1);
        }

        BuildThumbnailStrip();
        ShowCurrentImage();
    }

    private static Image CreateThumbnailPreservingAspect(Image sourceImage, int targetWidth, int targetHeight)
    {
        var thumbnail = new Bitmap(targetWidth, targetHeight, PixelFormat.Format32bppArgb);

        using (var graphics = Graphics.FromImage(thumbnail))
        {
            graphics.Clear(Color.FromArgb(35, 35, 39));
            graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            graphics.CompositingQuality = System.Drawing.Drawing2D.CompositingQuality.HighQuality;
            graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;

            var scale = Math.Min((double)targetWidth / sourceImage.Width, (double)targetHeight / sourceImage.Height);
            var scaledWidth = (int)Math.Round(sourceImage.Width * scale);
            var scaledHeight = (int)Math.Round(sourceImage.Height * scale);
            var x = (targetWidth - scaledWidth) / 2;
            var y = (targetHeight - scaledHeight) / 2;

            graphics.DrawImage(sourceImage, x, y, scaledWidth, scaledHeight);
        }

        return thumbnail;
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
            _normalWindowBounds = RestoreBounds;
            _toolbar.Visible = false;
            _thumbnailStrip.Visible = false;
            _statusLabel.Visible = false;
            FormBorderStyle = FormBorderStyle.None;
            WindowState = FormWindowState.Normal;
            Bounds = Screen.FromControl(this).Bounds;
            Location = new Point(0, 0);
            TopMost = true;
            _mainMenuStrip.Visible = true;
            _mainMenuStrip.Height = FullscreenMenuStripHeight;
            _fullscreenMenuItem.Text = "Exit fullscreen (F11)";
        }
        else
        {
            _toolbar.Visible = true;
            _thumbnailStrip.Visible = true;
            _statusLabel.Visible = true;
            WindowState = FormWindowState.Normal;
            FormBorderStyle = FormBorderStyle.Sizable;
            TopMost = false;
            Bounds = _normalWindowBounds;
            _mainMenuStrip.Visible = true;
            _mainMenuStrip.Height = FullscreenMenuStripHeight;
            _fullscreenMenuItem.Text = "Fullscreen (F11)";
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
        _lastFitZoomFactor = 1.0;
        _hasInitializedZoom = true;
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
            _pictureBox.Capture = true;
            _pictureBox.Cursor = Cursors.SizeAll;
        }
    }

    private void OnPictureBoxMouseMove(object? sender, MouseEventArgs e)
    {
        if (!_isPanning)
        {
            return;
        }

        if (_pictureBox.Capture == false)
        {
            _pictureBox.Capture = true;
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
        EndPan();
    }

    private void OnPictureBoxMouseLeave(object? sender, EventArgs e)
    {
        if (_isPanning && _pictureBox.Capture)
        {
            return;
        }

        EndPan();
    }

    private void EndPan()
    {
        if (!_isPanning)
        {
            return;
        }

        _isPanning = false;
        _pictureBox.Capture = false;
        _pictureBox.Cursor = Cursors.Default;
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

        var fitZoom = CalculateFitZoomFactor(image.Size);
        if (!_hasInitializedZoom)
        {
            _zoomFactor = fitZoom;
            _lastFitZoomFactor = fitZoom;
            _hasInitializedZoom = true;
        }
        else
        {
            var relativeZoom = _lastFitZoomFactor > 0 ? _zoomFactor / _lastFitZoomFactor : 1.0;
            _zoomFactor = Math.Clamp(fitZoom * relativeZoom, 0.25, 4.0);
            _lastFitZoomFactor = fitZoom;
        }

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

    private sealed class ModernColorTable : ProfessionalColorTable
    {
        public override Color MenuStripGradientBegin => Color.FromArgb(38, 40, 44);
        public override Color MenuStripGradientEnd => Color.FromArgb(28, 30, 33);
        public override Color ToolStripGradientBegin => Color.FromArgb(42, 45, 50);
        public override Color ToolStripGradientEnd => Color.FromArgb(32, 35, 39);
        public override Color ToolStripBorder => Color.FromArgb(64, 68, 74);
        public override Color MenuBorder => Color.FromArgb(70, 76, 82);
        public override Color ToolStripDropDownBackground => Color.FromArgb(31, 33, 37);
        public override Color ImageMarginGradientBegin => Color.FromArgb(33, 35, 39);
        public override Color ImageMarginGradientMiddle => Color.FromArgb(33, 35, 39);
        public override Color ImageMarginGradientEnd => Color.FromArgb(33, 35, 39);
        public override Color MenuItemSelected => Color.FromArgb(79, 92, 142);
        public override Color MenuItemBorder => Color.FromArgb(102, 117, 170);
        public override Color MenuItemSelectedGradientBegin => Color.FromArgb(79, 92, 142);
        public override Color MenuItemSelectedGradientEnd => Color.FromArgb(67, 79, 127);
        public override Color MenuItemPressedGradientBegin => Color.FromArgb(64, 75, 118);
        public override Color MenuItemPressedGradientEnd => Color.FromArgb(55, 65, 101);
        public override Color ToolStripContentPanelGradientBegin => Color.FromArgb(30, 32, 36);
        public override Color ToolStripContentPanelGradientEnd => Color.FromArgb(25, 27, 31);
        public override Color SeparatorDark => Color.FromArgb(73, 77, 84);
        public override Color SeparatorLight => Color.FromArgb(48, 51, 57);
        public override Color ButtonSelectedGradientBegin => Color.FromArgb(91, 106, 169);
        public override Color ButtonSelectedGradientMiddle => Color.FromArgb(75, 92, 154);
        public override Color ButtonSelectedGradientEnd => Color.FromArgb(66, 81, 137);
        public override Color ButtonSelectedBorder => Color.FromArgb(122, 138, 197);
        public override Color ButtonPressedGradientBegin => Color.FromArgb(61, 75, 126);
        public override Color ButtonPressedGradientMiddle => Color.FromArgb(53, 65, 109);
        public override Color ButtonPressedGradientEnd => Color.FromArgb(46, 57, 94);
        public override Color ButtonPressedBorder => Color.FromArgb(93, 110, 171);
    }

    private sealed class DarkToolStripRenderer : ToolStripProfessionalRenderer
    {
        public DarkToolStripRenderer() : base(new ModernColorTable())
        {
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            if (e.Item is ToolStripMenuItem or ToolStripButton or ToolStripComboBox or ToolStripLabel)
            {
                e.TextColor = Color.White;
            }

            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = Color.White;
            base.OnRenderArrow(e);
        }
    }
}

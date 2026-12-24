using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Hwa.Jackets;
using UnbeatableBmsViewer.Models;
using UnbeatableBmsViewer.Services;

namespace UnbeatableBmsViewer;

public partial class MainWindow : Window
{
    private List<SongEntry> _allSongs = [];
    private List<SongEntry> _filteredSongs = [];
    private List<ChartSlot> _currentSlots = [];
    private SongEntry? _currentSong;
    private int _coverGeneration;
    private ParsedChart? _currentChart;
    private string _currentBms = string.Empty;
    private string _currentWarning = string.Empty;
    // 늦게 끝난 이전 스캔/로드 결과가 현재 상태를 덮어쓰지 않도록 요청 세대 번호로 구분
    private int _scanGeneration;
    private int _chartLoadGeneration;
    private bool _exportBusy;
    private bool _isClosed;

    public MainWindow()
    {
        InitializeComponent();
        var jackets = new JacketLoader("unbeatable"); // 곡 목록의 자켓을 읽는다.
        Closed += (_, _) => jackets.Dispose();
        InitGuide();
        PathBox.Text = UnbeatableScanner.DefaultGamePath;
        _ = ScanAsync();
    }

    protected override void OnClosed(EventArgs e)
    {
        _isClosed = true;
        _scanGeneration++;
        _coverGeneration++;
        _chartLoadGeneration++;
        (CoverImage.Source as IDisposable)?.Dispose();
        CoverImage.Source = null;
        base.OnClosed(e);
    }

    private void OnScanClicked(object? sender, RoutedEventArgs e) => _ = ScanAsync();

    private async Task ScanAsync()
    {
        string root = PathBox.Text ?? string.Empty;
        int scanGeneration = ++_scanGeneration;
        StatusText.Text = "스캔 중...";
        _chartLoadGeneration++;
        SongList.ItemsSource = null;
        ChartCombo.ItemsSource = null;
        _currentSong = null;
        _currentChart = null;
        _currentBms = string.Empty;
        _currentWarning = string.Empty;
        SongTitleText.Text = "곡을 선택하세요";
        _ = ShowCoverAsync(null);
        ChartInfoText.Text = "곡과 난이도를 선택하면 BMS가 표시됩니다.";
        BmsPreviewBox.Text = string.Empty;
        RawPreviewBox.Text = string.Empty;
        UpdateExportButtons();

        try
        {
            var failures = new List<string>();
            var songs = await Task.Run(() => UnbeatableScanner.ScanSongs(root, failures));
            if (_isClosed || scanGeneration != _scanGeneration) return;
            _allSongs = songs.ToList();
            ApplyFilter();
            StatusText.Text = UnbeatableScanner.FormatScanSummary(_allSongs.Count, failures);
        }
        catch (Exception ex)
        {
            if (!_isClosed && scanGeneration == _scanGeneration)
                StatusText.Text = $"스캔 실패: {ex.Message}";
        }
    }

    private void OnSearchChanged(object? sender, TextChangedEventArgs e) => ApplyFilter();

    private void ApplyFilter()
    {
        string q = (SearchBox.Text ?? string.Empty).Trim();
        _filteredSongs = string.IsNullOrEmpty(q)
            ? _allSongs
            : _allSongs.Where(s =>
                s.Title.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                s.Artist.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        SongList.ItemsSource = _filteredSongs.Select(s => new SongRow(s.Title, s.Artist, $"채보 {s.Charts.Count}개", s.Jacket)).ToList();
    }

    private void OnSongSelected(object? sender, SelectionChangedEventArgs e)
    {
        int idx = SongList.SelectedIndex;
        if (idx < 0 || idx >= _filteredSongs.Count) return;

        var song = _filteredSongs[idx];
        _chartLoadGeneration++; // 이전 곡의 차트 로드 결과 무시
        _currentSong = song;
        _currentChart = null;
        _currentBms = string.Empty;
        _currentWarning = string.Empty;
        UpdateExportButtons();
        SongTitleText.Text = string.IsNullOrWhiteSpace(song.Artist) ? song.Title : $"{song.Title} - {song.Artist}";
        _ = ShowCoverAsync(song);
        _currentSlots = song.Charts.ToList();
        ChartCombo.ItemsSource = _currentSlots.Select(s => $"[{s.Difficulty}] {s.Name}").ToList();
        if (_currentSlots.Count > 0)
            ChartCombo.SelectedIndex = 0;
        else
        {
            ChartInfoText.Text = "표시할 차트가 없습니다.";
            BmsPreviewBox.Text = string.Empty;
            RawPreviewBox.Text = string.Empty;
        }
    }

    private async Task ShowCoverAsync(SongEntry? song)
    {
        int generation = ++_coverGeneration;
        (CoverImage.Source as IDisposable)?.Dispose();
        CoverImage.Source = null;
        NoCoverText.IsVisible = true;
        if (song?.Jacket == null) return;
        try
        {
            var cover = await Task.Run(() => UnbeatableScanner.LoadCover(song) is { } pixels ? JacketLoader.ToBitmap(pixels) : null);
            if (_isClosed || generation != _coverGeneration) // 그 사이 다른 곡이 선택되거나 창이 닫힘
            {
                cover?.Dispose();
                return;
            }
            CoverImage.Source = cover;
            NoCoverText.IsVisible = cover == null;
        }
        catch (Exception ex)
        {
            if (!_isClosed && generation == _coverGeneration)
                StatusText.Text = $"커버를 읽지 못했습니다: {ex.Message}";
        }
    }

    private async void OnChartSelected(object? sender, SelectionChangedEventArgs e)
    {
        // 검색으로 SongList.ItemsSource가 바뀌어도 현재 선택된 곡과 _currentSlots가 어긋나지 않도록 _currentSong을 기준으로 사용
        var song = _currentSong;
        int chartIdx = ChartCombo.SelectedIndex;
        if (song == null || chartIdx < 0 || chartIdx >= _currentSlots.Count) return;

        var slot = _currentSlots[chartIdx];
        int generation = ++_chartLoadGeneration;
        _currentChart = null;
        _currentBms = string.Empty;
        _currentWarning = string.Empty;
        UpdateExportButtons();
        StatusText.Text = $"{song.Title} / {slot.Difficulty} 변환 중...";

        try
        {
            var (chart, export) = await Task.Run(() =>
            {
                var c = UnbeatableScanner.LoadChart(song, slot);
                var ex = BmsExporter.Export(c, song.Title);
                return (c, ex);
            });
            if (_isClosed || generation != _chartLoadGeneration) return; // 그 사이 다른 곡/차트가 선택되거나 창이 닫힘
            string bms = export.Text;
            _currentChart = chart;
            _currentBms = bms;
            _currentWarning = export.WarningText;

            ChartInfoText.Text =
                $"BPM {chart.InitialBpm:0.##}  |  노트 {chart.Notes.Count} (탭 {chart.TapCount}, 롱 {chart.HoldCount})  |  길이 {chart.DurationSec:0.0}초";
            BmsPreviewBox.Text = bms;
            RawPreviewBox.Text = chart.RawPreviewText;
            UpdateExportButtons();
            StatusText.Text = WithWarning("로드 완료", _currentWarning);
        }
        catch (Exception ex)
        {
            if (!_isClosed && generation == _chartLoadGeneration)
                StatusText.Text = $"차트 파싱 실패: {ex.Message}";
        }
    }

    private async void OnExportBmsClicked(object? sender, RoutedEventArgs e)
    {
        if (_currentChart == null || string.IsNullOrEmpty(_currentBms) || _exportBusy) return;
        var chart = _currentChart;
        string bms = _currentBms;
        string warning = _currentWarning;
        BeginExport();
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "BMS 파일 저장",
                SuggestedFileName = FileNameSanitizer.Sanitize($"{chart.SongId}_{chart.ChartName}", "chart") + ".bms",
                DefaultExtension = "bms",
            });
            if (file == null || _isClosed) return;
            await using var stream = await file.OpenWriteAsync();
            if (stream.CanSeek) stream.SetLength(0);
            await using var writer = new StreamWriter(stream, new System.Text.UTF8Encoding(false));
            await writer.WriteAsync(bms);
            if (!_isClosed)
                StatusText.Text = WithWarning($"저장됨: {file.Name}", warning);
        }
        catch (Exception ex)
        {
            if (!_isClosed)
                StatusText.Text = $"저장 실패: {ex.Message}";
        }
        finally
        {
            EndExport();
        }
    }

    private async void OnCopyBmsClicked(object? sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_currentBms) || Clipboard == null || _exportBusy) return;
        string bms = _currentBms;
        BeginExport();
        try
        {
            await Clipboard.SetTextAsync(bms);
            if (!_isClosed)
                StatusText.Text = "BMS 텍스트를 클립보드에 복사했습니다.";
        }
        catch (Exception ex)
        {
            if (!_isClosed)
                StatusText.Text = $"복사 실패: {ex.Message}";
        }
        finally
        {
            EndExport();
        }
    }

    private async void OnExportPackageClicked(object? sender, RoutedEventArgs e)
    {
        if (_currentSong == null || _currentSlots.Count == 0 || _exportBusy) return;

        var song = _currentSong;
        var slots = _currentSlots.ToList();
        string root = PathBox.Text ?? string.Empty;
        BeginExport();
        try
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "추출할 상위 폴더 선택",
                AllowMultiple = false
            });
            if (folders.Count == 0 || _isClosed) return;
            string? parentDir = folders[0].TryGetLocalPath();
            if (string.IsNullOrEmpty(parentDir)) return;

            StatusText.Text = $"{song.Title} 추출 중 (오디오 + 커버 + BMS)...";

            string outDir = Path.Combine(parentDir, FileNameSanitizer.Sanitize(song.Id, "song"));

            int bmsSaved = 0;
            int mergedNotes = 0;
            var warnings = new List<string>();
            bool audioSaved = false;
            bool coverSaved = false;
            await Task.Run(() =>
            {
                Directory.CreateDirectory(outDir);
                var audio = UnbeatableScanner.ExtractAudioBytes(root, song);
                if (audio is { } a)
                {
                    string ext = FileNameSanitizer.Sanitize(a.Ext.TrimStart('.'), "bin");
                    File.WriteAllBytes(Path.Combine(outDir, $"music.{ext}"), a.Bytes);
                    audioSaved = true;
                    if (a.Note != null) warnings.Add(a.Note);
                }

                if (UnbeatableScanner.LoadCover(song) is { } pixels)
                {
                    using var cover = JacketLoader.ToBitmap(pixels);
                    using var stream = File.Create(Path.Combine(outDir, "cover.png"));
                    cover.Save(stream, new PngBitmapEncoderOptions());
                    coverSaved = true;
                }

                // 같은 난이도 이름이 여러 개면 "Hard (2).bms"처럼 번호를 붙여 덮어쓰지 않는다
                var usedNames = FileNameSanitizer.CreateNameSet();
                foreach (var slot in slots)
                {
                    var chart = UnbeatableScanner.LoadChart(song, slot);
                    var export = BmsExporter.Export(chart, song.Title);
                    string fileName = FileNameSanitizer.MakeUniqueFileName(slot.Difficulty, ".bms", usedNames, "chart");
                    File.WriteAllText(Path.Combine(outDir, fileName), export.Text, new System.Text.UTF8Encoding(false));
                    bmsSaved++;
                    mergedNotes += export.MergedNotes;
                    warnings.AddRange(export.Warnings);
                }
            });

            if (!_isClosed)
            {
                StatusText.Text = WithWarning(
                    $"추출 완료: {outDir} (BMS {bmsSaved}개, 오디오 {(audioSaved ? "O" : "X")}, 커버 {(coverSaved ? "O" : "X")})",
                    BmsExportResult.FormatWarnings(mergedNotes, warnings));
            }
        }
        catch (Exception ex)
        {
            if (!_isClosed)
                StatusText.Text = $"추출 실패: {ex.Message}";
        }
        finally
        {
            EndExport();
        }
    }

    private void BeginExport()
    {
        _exportBusy = true;
        UpdateExportButtons();
    }

    private void EndExport()
    {
        _exportBusy = false;
        UpdateExportButtons();
    }

    /// <summary>내보내기 중에는 버튼을 잠그고, 끝나면 현재 로드 상태에 맞춰 다시 켠다.</summary>
    private void UpdateExportButtons()
    {
        bool chartReady = !_exportBusy && _currentChart != null && !string.IsNullOrEmpty(_currentBms);
        ExportBmsBtn.IsEnabled = chartReady;
        CopyBmsBtn.IsEnabled = chartReady;
        ExportPkgBtn.IsEnabled = chartReady && _currentSong != null && _currentSlots.Count > 0;
    }

    private static string WithWarning(string message, string warning) =>
        string.IsNullOrEmpty(warning) ? message : $"{message} — 경고: {warning}";
}

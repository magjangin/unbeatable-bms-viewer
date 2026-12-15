using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using UnbeatableBmsViewer.Models;
using UnbeatableBmsViewer.Services;

namespace UnbeatableBmsViewer;

public partial class MainWindow : Window
{
    private List<SongEntry> _allSongs = [];
    private List<SongEntry> _filteredSongs = [];
    private List<ChartSlot> _currentSlots = [];
    private SongEntry? _currentSong;
    private ParsedChart? _currentChart;
    private string _currentBms = string.Empty;

    public MainWindow()
    {
        InitializeComponent();
        PathBox.Text = UnbeatableScanner.DefaultGamePath;
        _ = ScanAsync();
    }

    private void OnScanClicked(object? sender, RoutedEventArgs e) => _ = ScanAsync();

    private async Task ScanAsync()
    {
        string root = PathBox.Text ?? string.Empty;
        StatusText.Text = "스캔 중...";
        SongList.ItemsSource = null;
        ChartCombo.ItemsSource = null;
        _currentSong = null;
        _currentChart = null;
        _currentBms = string.Empty;
        SongTitleText.Text = "곡을 선택하세요";
        ExportBmsBtn.IsEnabled = false;
        CopyBmsBtn.IsEnabled = false;
        ExportPkgBtn.IsEnabled = false;

        try
        {
            var songs = await Task.Run(() => UnbeatableScanner.ScanSongs(root));
            _allSongs = songs.ToList();
            ApplyFilter();
            StatusText.Text = $"{_allSongs.Count}곡 발견";
        }
        catch (Exception ex)
        {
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
        SongList.ItemsSource = _filteredSongs.Select(s => $"{s.Title} ({s.Charts.Count})").ToList();
    }

    private void OnSongSelected(object? sender, SelectionChangedEventArgs e)
    {
        int idx = SongList.SelectedIndex;
        if (idx < 0 || idx >= _filteredSongs.Count) return;

        var song = _filteredSongs[idx];
        _currentSong = song;
        SongTitleText.Text = string.IsNullOrWhiteSpace(song.Artist) ? song.Title : $"{song.Title} - {song.Artist}";
        _currentSlots = song.Charts.ToList();
        ChartCombo.ItemsSource = _currentSlots.Select(s => $"[{s.Difficulty}] {s.Name}").ToList();
        if (_currentSlots.Count > 0)
            ChartCombo.SelectedIndex = 0;
    }

    private async void OnChartSelected(object? sender, SelectionChangedEventArgs e)
    {
        int songIdx = SongList.SelectedIndex;
        int chartIdx = ChartCombo.SelectedIndex;
        if (songIdx < 0 || songIdx >= _filteredSongs.Count) return;
        if (chartIdx < 0 || chartIdx >= _currentSlots.Count) return;

        var song = _filteredSongs[songIdx];
        var slot = _currentSlots[chartIdx];
        StatusText.Text = $"{song.Title} / {slot.Difficulty} 변환 중...";

        try
        {
            var chart = await Task.Run(() => UnbeatableScanner.LoadChart(song, slot));
            string bms = await Task.Run(() => BmsExporter.ToBms(chart, song.Title));
            _currentChart = chart;
            _currentBms = bms;

            ChartInfoText.Text =
                $"BPM {chart.InitialBpm:0.##}  |  노트 {chart.Notes.Count} (탭 {chart.TapCount}, 롱 {chart.HoldCount})  |  길이 {chart.DurationSec:0.0}초";
            BmsPreviewBox.Text = bms;
            RawPreviewBox.Text = chart.RawPreviewText;
            ExportBmsBtn.IsEnabled = true;
            CopyBmsBtn.IsEnabled = true;
            ExportPkgBtn.IsEnabled = true;
            StatusText.Text = "로드 완료";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"차트 파싱 실패: {ex.Message}";
        }
    }

    private async void OnExportBmsClicked(object? sender, RoutedEventArgs e)
    {
        if (_currentChart == null || string.IsNullOrEmpty(_currentBms)) return;
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "BMS 파일 저장",
            SuggestedFileName = $"{_currentChart.SongId}_{_currentChart.ChartName}.bms",
            DefaultExtension = "bms",
        });
        if (file == null) return;
        await using var stream = await file.OpenWriteAsync();
        await using var writer = new StreamWriter(stream, new System.Text.UTF8Encoding(false));
        await writer.WriteAsync(_currentBms);
        StatusText.Text = $"저장됨: {file.Name}";
    }

    private async void OnCopyBmsClicked(object? sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_currentBms) || Clipboard == null) return;
        await Clipboard.SetTextAsync(_currentBms);
        StatusText.Text = "BMS 텍스트를 클립보드에 복사했습니다.";
    }

    private async void OnExportPackageClicked(object? sender, RoutedEventArgs e)
    {
        if (_currentSong == null || _currentSlots.Count == 0) return;

        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "추출할 상위 폴더 선택",
            AllowMultiple = false
        });
        if (folders.Count == 0) return;
        string? parentDir = folders[0].TryGetLocalPath();
        if (string.IsNullOrEmpty(parentDir)) return;

        var song = _currentSong;
        var slots = _currentSlots.ToList();
        string root = PathBox.Text ?? string.Empty;
        StatusText.Text = $"{song.Title} 추출 중 (오디오 + BMS)...";

        try
        {
            string outDir = Path.Combine(parentDir, song.Id);
            Directory.CreateDirectory(outDir);

            int bmsSaved = 0;
            bool audioSaved = false;
            await Task.Run(() =>
            {
                var audio = UnbeatableScanner.ExtractAudioBytes(root, song);
                if (audio is { } a)
                {
                    File.WriteAllBytes(Path.Combine(outDir, $"music.{a.Ext}"), a.Bytes);
                    audioSaved = true;
                }

                foreach (var slot in slots)
                {
                    var chart = UnbeatableScanner.LoadChart(song, slot);
                    string bms = BmsExporter.ToBms(chart, song.Title);
                    File.WriteAllText(Path.Combine(outDir, $"{slot.Difficulty}.bms"), bms, new System.Text.UTF8Encoding(false));
                    bmsSaved++;
                }
            });

            StatusText.Text = $"추출 완료: {outDir} (BMS {bmsSaved}개, 오디오 {(audioSaved ? "O" : "X")})";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"추출 실패: {ex.Message}";
        }
    }
}

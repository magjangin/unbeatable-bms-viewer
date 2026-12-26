using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace UnbeatableBmsViewer;

/// <summary>
/// 처음 쓰는 사람을 위한 안내와 단축키. 곡을 읽고 내보내는 흐름(MainWindow.axaml.cs)은 건드리지 않고,
/// 목록·미리보기 칸의 상태만 지켜보다가 안내를 켜고 끈다. BMS 뷰어 7곳이 같은 파일을 쓴다.
/// </summary>
public partial class MainWindow
{
    private void InitGuide()
    {
        SongList.PropertyChanged += (_, e) =>
        {
            if (e.Property == ItemsControl.ItemCountProperty) UpdateListGuide();
        };
        StatusText.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBlock.TextProperty) UpdateListGuide();
        };
        BmsPreviewBox.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.TextProperty) UpdatePreviewGuide();
        };
        PathBox.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            _ = ScanAsync();
        };

        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, (_, e) =>
            e.DragEffects = DroppedFolder(e) is null ? DragDropEffects.None : DragDropEffects.Copy);
        AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            if (DroppedFolder(e) is { } folder) ScanFolder(folder);
        });

        UpdateListGuide();
        UpdatePreviewGuide();
    }

    private static string? DroppedFolder(DragEventArgs e) =>
        e.DataTransfer.TryGetFiles()?.OfType<IStorageFolder>().FirstOrDefault()?.TryGetLocalPath();

    private void ScanFolder(string folder)
    {
        PathBox.Text = folder;
        _ = ScanAsync();
    }

    private void UpdateListGuide()
    {
        ListGuide.IsVisible = SongList.ItemCount == 0;
        if (!ListGuide.IsVisible) return;

        bool searching = !string.IsNullOrWhiteSpace(SearchBox.Text);
        bool scanning = StatusText.Text?.EndsWith("중...", StringComparison.Ordinal) == true;
        (ListGuideTitle.Text, ListGuideText.Text) = scanning
            ? ("찾는 중…", "게임 폴더를 읽고 있습니다.")
            : searching
                ? ("검색 결과가 없습니다", "다른 말로 찾거나 검색어를 지워 보세요.")
                : ("찾은 곡이 없습니다", "게임이 설치된 폴더를 고르거나, 폴더를 이 창에 끌어다 놓으세요.");
        ListGuideClear.IsVisible = searching && !scanning;
        ListGuideBrowse.IsVisible = !searching && !scanning;
    }

    private void UpdatePreviewGuide()
    {
        bool empty = string.IsNullOrEmpty(BmsPreviewBox.Text);
        PreviewGuide.IsVisible = empty;
        PreviewTabs.IsVisible = !empty;
    }

    private async void OnBrowseClicked(object? sender, RoutedEventArgs e)
    {
        try
        {
            var picked = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "게임이 설치된 폴더 선택",
                AllowMultiple = false,
            });
            if (_isClosed) return;
            if (picked.FirstOrDefault()?.TryGetLocalPath() is { } folder) ScanFolder(folder);
        }
        catch (Exception ex)
        {
            if (!_isClosed)
                StatusText.Text = $"폴더 선택 실패: {ex.Message}";
        }
    }

    private void OnClearSearchClicked(object? sender, RoutedEventArgs e)
    {
        SearchBox.Text = string.Empty;
        SearchBox.Focus();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled) return;
        if (e.Key == Key.F5)
        {
            _ = ScanAsync();
        }
        else if (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.F)
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
        }
        else if (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.S && ExportBmsBtn.IsEnabled)
        {
            OnExportBmsClicked(this, new RoutedEventArgs());
        }
        else if (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.E && ExportPkgBtn.IsEnabled)
        {
            OnExportPackageClicked(this, new RoutedEventArgs());
        }
        else
        {
            return;
        }
        e.Handled = true;
    }
}

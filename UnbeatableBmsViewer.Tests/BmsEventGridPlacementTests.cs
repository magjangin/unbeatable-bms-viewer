using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnbeatableBmsViewer.Services;
using Xunit;

namespace UnbeatableBmsViewer.Tests;

/// <summary>192분할 격자 밖에 놓인 노트의 배치 규칙. -rs판의 grid_* 테스트와 같은 값을 쓴다.</summary>
public class BmsEventGridPlacementTests
{
    private static List<string> Render(BmsEventGrid grid)
    {
        var sb = new StringBuilder();
        grid.AppendLines(sb);
        Assert.Equal(0, grid.MergedCount);
        return sb.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.TrimEnd('\r')).ToList();
    }

    private static List<double> Positions(string line)
    {
        string data = line[7..];
        int n = data.Length / 2;
        return Enumerable.Range(0, n).Where(i => data.Substring(i * 2, 2) != "00").Select(i => (double)i / n).ToList();
    }

    [Theory]
    [InlineData(5)]
    [InlineData(7)]
    [InlineData(11)]
    public void OffGridNotes_AreRoundedTo768ths(int div)
    {
        // 5·7연음은 192분할로 놓으면 최대 1/384마디(BPM 120에서 5.2ms) 어긋난다
        var grid = new BmsEventGrid();
        for (int i = 0; i < div; i++)
            Assert.True(grid.PlaceTap((double)i / div, "11", "01"));
        var got = Positions(Assert.Single(Render(grid)));
        Assert.Equal(div, got.Count);
        for (int i = 0; i < div; i++)
            Assert.True(Math.Abs(got[i] - (double)i / div) <= 0.5001 / 768, $"1/{div} #{i}: {got[i]}");
    }

    [Fact]
    public void JitteredNotes_StayOnThe192Grid()
    {
        // 음원 시각에서 되돌린 위치의 작은 흔들림 때문에 줄이 768칸으로 늘어나지 않는다
        var grid = new BmsEventGrid();
        grid.PlaceTap(0.25 + 0.0005, "11", "01");
        grid.PlaceTap(0.75 - 0.0005, "11", "01");
        Assert.Equal("#00011:00010001", Assert.Single(Render(grid)));
    }

    [Fact]
    public void OnlyNearMeasureEnds_AreCarriedToTheNextMeasure()
    {
        var grid = new BmsEventGrid();
        grid.PlaceTap(1.0 - 0.4 / 768, "11", "01");
        grid.PlaceTap(3.0 - 1.4 / 768, "11", "01");
        var lines = Render(grid);
        Assert.Equal("#00111:01", lines[0]);
        Assert.StartsWith("#00211:", lines[1]);
        Assert.Equal(767.0 / 768, Assert.Single(Positions(lines[1])));
    }
}

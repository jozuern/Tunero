using System.Windows;
using Optimizer.App.Views;
using Optimizer.Core.Storage;

namespace Optimizer.App.Tests;

/// <summary>
/// The treemap lays out a folder by calling itself once per level. A chain of nested folders that each hold only the
/// next one never gets a smaller rectangle, so without a limit the layout went as deep as the tree, and a few thousand
/// levels (a tool that copied a folder into itself) overflowed the stack of the window's thread.
/// </summary>
public sealed class TreemapDepthTests
{
    [Fact]
    public void AChainOfNestedFoldersIsLaidOutToAFixedDepth()
    {
        const int levels = 1000;
        var b = new DiskTree.Builder(@"Q:");
        var folder = b.Root;
        for (var i = 0; i < levels; i++) folder = b.AddFolder(folder, "d", default, EntryFlags.None);
        b.AddFile(folder, "big.bin", 1_000_000, -1, default, EntryFlags.None);
        var tree = b.Build(ScanReader.Folders, TimeSpan.Zero);

        var cells = 0;
        Exception? error = null;
        var sta = new Thread(() =>
        {
            try
            {
                var view = new TreemapView { Tree = tree, Folder = tree.Root };
                view.Measure(new Size(800, 600));
                view.Arrange(new Rect(0, 0, 800, 600));
                cells = view.CellCount;
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        sta.SetApartmentState(ApartmentState.STA);
        sta.Start();
        sta.Join();

        Assert.Null(error);
        // The folders down to the limit, the last of them as one tile: not one rectangle per level of the tree.
        Assert.InRange(cells, 2, TreemapView.MaxDepth);
    }
}

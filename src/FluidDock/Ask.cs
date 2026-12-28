using System.Windows;

namespace FluidDock;

/// <summary>
/// Windows' own questions and messages, each on a thread of its own. On the dock's thread they would belong to the menu
/// or sheet that was just used, and break when that closes a moment later; and the dock would stand still behind them.
/// </summary>
public static class Ask
{
    private static Task<T> Alone<T>(Func<T> show)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() => { try { done.SetResult(show()); } catch (Exception e) { done.SetException(e); } }) { IsBackground = true, Name = "Question" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }

    /// <summary>The path of a folder, or null when the user chose none.</summary>
    public static Task<string?> FolderAsync(string title) => Alone(() =>
    {
        var ask = new Microsoft.Win32.OpenFolderDialog { Title = title };
        return ask.ShowDialog() == true ? ask.FolderName : null;
    });

    public static void Tell(string text, string title) => _ = Alone(() => MessageBox.Show(text, title, MessageBoxButton.OK, MessageBoxImage.Warning));
}

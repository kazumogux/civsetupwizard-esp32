using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace CivSetupWizard.UI;

/// <summary>
/// 画面の組み替え中に、途中状態を描かせないための描画ロック。
/// 対象コントロールのトップレベルウィンドウを LockWindowUpdate で止め、
/// Dispose 時に解放する。UI スレッド専用・入れ子可（参照カウント）。
/// ハンドル未生成時やロック失敗時は無効なスコープを返し、処理は続行する。
/// </summary>
internal static class RedrawScope
{
    private static readonly Dictionary<IntPtr, int> Counts = new();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool LockWindowUpdate(IntPtr hWndLock);

    public static IDisposable Lock(Control control)
    {
        var root = control.TopLevelControl ?? control;
        if (!root.IsHandleCreated)
        {
            return NullScope.Instance;
        }

        var handle = root.Handle;
        if (Counts.TryGetValue(handle, out var count))
        {
            Counts[handle] = count + 1;
            return new Scope(handle);
        }

        if (!LockWindowUpdate(handle))
        {
            return NullScope.Instance;
        }

        Counts[handle] = 1;
        return new Scope(handle);
    }

    private static void Release(IntPtr handle)
    {
        if (!Counts.TryGetValue(handle, out var count))
        {
            return;
        }

        if (count > 1)
        {
            Counts[handle] = count - 1;
            return;
        }

        Counts.Remove(handle);
        LockWindowUpdate(IntPtr.Zero);
    }

    private sealed class Scope(IntPtr handle) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            Release(handle);
        }
    }

    private sealed class NullScope : IDisposable
    {
        public static readonly NullScope Instance = new();

        public void Dispose()
        {
        }
    }
}

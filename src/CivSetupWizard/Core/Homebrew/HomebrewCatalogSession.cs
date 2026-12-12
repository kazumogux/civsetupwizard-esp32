namespace CivSetup.Core.Homebrew;

/// <summary>
/// ウィザード内で共有するソフト一覧（同梱カタログ＋hblist 更新結果）。
/// 「5 SD準備」で入場時に 1 回だけ自動更新し、「10 Express」では開くたびに
/// 自動更新する（1 ページ目のショートカットで「5」を飛ばしても最新になる）。
/// 「8 アプリ」は手動更新のみ。更新の同時実行は 1 つに絞る。
/// 更新結果は「5 SD準備」「8 アプリ」「10 Express」で同じ一覧を見る。
/// 取得に失敗した場合は同梱（または前回の）一覧のまま続ける。
/// </summary>
public static class HomebrewCatalogSession
{
    private static readonly object Gate = new();
    private static IReadOnlyList<HomebrewApp>? _bundled;
    private static IReadOnlyList<HomebrewApp> _current = Array.Empty<HomebrewApp>();
    private static bool _autoRefreshAttempted;
    private static bool _refreshInProgress;

    /// <summary>同梱カタログを初回だけ登録する（2 回目以降は無視）。</summary>
    public static void Initialize(IReadOnlyList<HomebrewApp> bundled)
    {
        lock (Gate)
        {
            if (_bundled is not null)
            {
                return;
            }

            _bundled = bundled;
            _current = bundled;
        }
    }

    /// <summary>現在の共有カタログ（更新済みなら更新後の一覧）。</summary>
    public static IReadOnlyList<HomebrewApp> Current
    {
        get
        {
            lock (Gate)
            {
                return _current;
            }
        }
    }

    /// <summary>同梱カタログ（未初期化なら空）。</summary>
    public static IReadOnlyList<HomebrewApp> Bundled
    {
        get
        {
            lock (Gate)
            {
                return _bundled ?? Array.Empty<HomebrewApp>();
            }
        }
    }

    /// <summary>
    /// 自動更新を開始してよいか。セッションで 1 回だけ true になる
    /// （失敗しても自動では再試行しない。手動更新はいつでも可能）。
    /// </summary>
    public static bool TryBeginAutoRefresh()
    {
        lock (Gate)
        {
            if (_autoRefreshAttempted || _refreshInProgress)
            {
                return false;
            }

            _autoRefreshAttempted = true;
            _refreshInProgress = true;
            return true;
        }
    }

    /// <summary>
    /// 入場ごとの自動更新（「10 Express」）や手動更新を開始してよいか。
    /// 既に更新中なら false（同時実行しない）。終わったら
    /// <see cref="EndRefresh"/> を呼ぶこと。
    /// </summary>
    public static bool TryBeginRefresh()
    {
        lock (Gate)
        {
            if (_refreshInProgress)
            {
                return false;
            }

            _refreshInProgress = true;
            return true;
        }
    }

    /// <summary>更新が終わったことを知らせる（成功・失敗どちらでも）。</summary>
    public static void EndRefresh()
    {
        lock (Gate)
        {
            _refreshInProgress = false;
        }
    }

    /// <summary>hblist から取得した一覧を同梱分とマージして共有カタログにする。</summary>
    public static HomebrewCatalogMerger.Result ApplyListed(IReadOnlyList<HomebrewApp> listed)
    {
        lock (Gate)
        {
            var merged = HomebrewCatalogMerger.Merge(
                _bundled ?? Array.Empty<HomebrewApp>(), listed);
            _current = merged.Apps;
            return merged;
        }
    }

    /// <summary>テスト用に状態を初期化する。</summary>
    public static void ResetForTests()
    {
        lock (Gate)
        {
            _bundled = null;
            _current = Array.Empty<HomebrewApp>();
            _autoRefreshAttempted = false;
            _refreshInProgress = false;
        }
    }
}

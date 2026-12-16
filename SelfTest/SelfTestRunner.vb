Imports System.IO
Imports System.Text

''' <summary>
''' 自動検証(無料版)。分類判定、プレビュー計画、移動+Undo復元、
''' 同名衝突(連番/スキップ)、異常入力、設定の保存往復、版の上限を確認し、
''' 架空サンプルを生成する。実フォルダには触らない。
''' </summary>
Public Module SelfTestRunner

    Private _passed As Integer
    Private _failed As Integer
    Private ReadOnly _log As New StringBuilder()

    Public Function Run(outputDir As String) As Integer
        _passed = 0
        _failed = 0
        _log.Clear()
        Directory.CreateDirectory(outputDir)
        Dim work = Path.Combine(outputDir, "work")
        If Directory.Exists(work) Then Directory.Delete(work, True)
        Directory.CreateDirectory(work)

        TestClassify()
        TestExtensionRules(work)
        TestPlan(work)
        TestPreviewExclusion(work)
        TestInUseAndRetry(work)
        TestMoveHistory(work)
        TestExecuteAndUndo(work)
        TestCollision(work)
        TestInvalidInput(work)
        TestSettings(outputDir)
        TestEditionGates()
        TestSamples(outputDir)

        Dim summary = $"selftest: {_passed} passed, {_failed} failed"
        _log.AppendLine(summary)
        Console.WriteLine(_log.ToString())
        File.WriteAllText(Path.Combine(outputDir, "selftest-report.txt"),
                          _log.ToString(), New UTF8Encoding(False))
        Return If(_failed = 0, 0, 1)
    End Function

    Private Sub Check(name As String, condition As Boolean, Optional detail As String = "")
        If condition Then
            _passed += 1
            _log.AppendLine($"PASS {name}")
        Else
            _failed += 1
            _log.AppendLine($"FAIL {name} {detail}")
        End If
    End Sub

    Private Sub CheckEqual(name As String, expected As String, actual As String)
        Check(name, String.Equals(expected, actual, StringComparison.Ordinal),
              $"(expected=[{expected}] actual=[{actual}])")
    End Sub

    Private Function MakeFile(dir As String, name As String, content As String,
                              Optional lastWrite As DateTime? = Nothing) As String
        Directory.CreateDirectory(dir)
        Dim path = IO.Path.Combine(dir, name)
        File.WriteAllText(path, content, New UTF8Encoding(False))
        If lastWrite.HasValue Then File.SetLastWriteTime(path, lastWrite.Value)
        Return path
    End Function

    ' ---------- 分類判定 ----------

    Private Sub TestClassify()
        CheckEqual("分類 画像", "画像", Classifier.Classify("photo.png"))
        CheckEqual("分類 画像(大文字拡張子)", "画像", Classifier.Classify("PHOTO.JPG"))
        CheckEqual("分類 動画", "動画", Classifier.Classify("movie.mp4"))
        CheckEqual("分類 音声", "音声", Classifier.Classify("song.flac"))
        CheckEqual("分類 文書", "文書", Classifier.Classify("report.pdf"))
        CheckEqual("分類 圧縮", "圧縮", Classifier.Classify("data.zip"))
        CheckEqual("分類 インストーラー", "インストーラー", Classifier.Classify("setup.msi"))
        CheckEqual("分類 その他(未知拡張子)", "その他", Classifier.Classify("data.xyz123"))
        CheckEqual("分類 その他(拡張子なし)", "その他", Classifier.Classify("README"))
        CheckEqual("分類 その他(空文字)", "その他", Classifier.Classify(""))
        Check("途中判定 crdownload", Classifier.IsIncomplete("file.zip.crdownload"))
        Check("途中判定 part", Classifier.IsIncomplete("movie.mp4.part"))
        Check("途中判定 通常ファイルは対象外", Not Classifier.IsIncomplete("photo.png"))
        Check("分類一覧は7件", Classifier.AllCategories.Count = 7)
    End Sub

    ' ---------- プレビュー計画 ----------

    Private Sub TestPlan(work As String)
        Dim src = Path.Combine(work, "plan-src")
        Dim dest = Path.Combine(work, "plan-dest")
        Dim now As New DateTime(2026, 12, 15, 12, 0, 0)
        MakeFile(src, "a.png", "img", now.AddDays(-40))
        MakeFile(src, "b.mp4", "mov", now.AddDays(-40))
        MakeFile(src, "c.zip.crdownload", "partial", now.AddDays(-40))
        MakeFile(src, "d.txt", "new", now.AddDays(-1))
        MakeFile(Path.Combine(src, "sub"), "e.png", "sub", now.AddDays(-40))

        Dim options As New OrganizeOptions With {.DestinationRoot = dest}
        Dim plan = Planner.BuildPlan(src, options, now)
        Check("計画 直下のみ4件(サブフォルダ除外)", plan.Count = 4, $"(actual={plan.Count})")
        Check("計画 移動3件", Enumerable.Count(plan, Function(p) p.Action = PlanAction.Move) = 3)
        Dim incomplete = plan.First(Function(p) p.FileName = "c.zip.crdownload")
        Check("計画 ダウンロード途中はスキップ", incomplete.Action = PlanAction.SkipIncomplete)
        Dim image = plan.First(Function(p) p.FileName = "a.png")
        CheckEqual("計画 画像の移動先", Path.Combine(dest, "画像", "a.png"), image.DestinationPath)
        Check("計画 プレビューでは移動しない", File.Exists(Path.Combine(src, "a.png")) AndAlso
              Not Directory.Exists(dest))

        ' 年月サブフォルダ
        Dim monthOptions As New OrganizeOptions With {
            .DestinationRoot = dest, .GroupByYearMonth = True}
        Dim monthPlan = Planner.BuildPlan(src, monthOptions, now)
        Dim monthImage = monthPlan.First(Function(p) p.FileName = "a.png")
        CheckEqual("計画 年月サブフォルダ",
                   Path.Combine(dest, "画像", "2026-11", "a.png"), monthImage.DestinationPath)

        ' 経過日数フィルタ(30日以上だけ)
        Dim ageOptions As New OrganizeOptions With {
            .DestinationRoot = dest, .MinAgeDays = 30}
        Dim agePlan = Planner.BuildPlan(src, ageOptions, now)
        Dim newFile = agePlan.First(Function(p) p.FileName = "d.txt")
        Check("計画 新しいファイルは対象外", newFile.Action = PlanAction.SkipTooNew)
        Check("計画 古いファイルは対象",
              agePlan.First(Function(p) p.FileName = "a.png").Action = PlanAction.Move)
    End Sub


    ' ---------- 拡張子ルール編集・保存 ----------

    Private Sub TestExtensionRules(work As String)
        Dim rules = New List(Of ExtensionRule) From {
            New ExtensionRule With {.Extension = "psd",
                                    .DestinationSubfolder = "デザイン素材"},
            New ExtensionRule With {.Extension = ".PNG",
                                    .DestinationSubfolder = "スクリーンショット"},
            New ExtensionRule With {.Extension = ".zip",
                                    .DestinationSubfolder = "使わない",
                                    .Enabled = False}}
        CheckEqual("拡張子ルール ドットなし指定", "デザイン素材",
                   ExtensionRuleEngine.ResolveSubfolder("design.psd", rules))
        CheckEqual("拡張子ルール 大文字小文字無視", "スクリーンショット",
                   ExtensionRuleEngine.ResolveSubfolder("photo.png", rules))
        Check("拡張子ルール 無効は使わない",
              ExtensionRuleEngine.ResolveSubfolder("data.zip", rules) Is Nothing)
        Check("拡張子ルール 一致なしはNothing",
              ExtensionRuleEngine.ResolveSubfolder("movie.mp4", rules) Is Nothing)
        CheckEqual("拡張子ルール 分類への反映", "デザイン素材",
                   Classifier.Classify("design.psd", rules))
        CheckEqual("拡張子ルール 一致なしは標準分類", "動画",
                   Classifier.Classify("movie.mp4", rules))
        Check("拡張子ルール 検証OK", ExtensionRuleEngine.Validate(rules).Count = 0)
        Dim bad = New List(Of ExtensionRule) From {
            New ExtensionRule With {.Extension = ".png",
                                    .DestinationSubfolder = "..\外"},
            New ExtensionRule With {.Extension = ".png",
                                    .DestinationSubfolder = "画像"}}
        Check("拡張子ルール 逸脱・重複を検出",
              ExtensionRuleEngine.Validate(bad).Count >= 2)
        Check("拡張子ルール 絶対パス拒否",
              Not ExtensionRuleEngine.IsSafeSubfolder("C:\Sample"))
        Check("拡張子ルール 入れ子フォルダ可",
              ExtensionRuleEngine.IsSafeSubfolder("仕事\請求書"))
        Check("拡張子ルール 既定ルールあり",
              ExtensionRuleEngine.DefaultRules().Count >= 10)

        ' 計画への反映と設定保存往復
        Dim src = Path.Combine(work, "ext-src")
        Dim dest = Path.Combine(work, "ext-dest")
        MakeFile(src, "design.psd", "psd")
        MakeFile(src, "photo.png", "png")
        Dim options As New OrganizeOptions With {
            .DestinationRoot = dest, .ExtensionRules = rules}
        Dim plan = Planner.BuildPlan(src, options, DateTime.Now)
        CheckEqual("拡張子ルール 計画の移動先",
                   Path.Combine(dest, "デザイン素材", "design.psd"),
                   plan.First(Function(i) i.FileName = "design.psd").DestinationPath)
        CheckEqual("拡張子ルール 計画の移動先2",
                   Path.Combine(dest, "スクリーンショット", "photo.png"),
                   plan.First(Function(i) i.FileName = "photo.png").DestinationPath)
    End Sub

    ' ---------- プレビュー個別除外 ----------

    Private Sub TestPreviewExclusion(work As String)
        Dim src = Path.Combine(work, "excl-src")
        Dim dest = Path.Combine(work, "excl-dest")
        Dim journalDir = Path.Combine(work, "excl-journal")
        MakeFile(src, "keep.png", "keep")
        MakeFile(src, "move.pdf", "move")
        Dim plan = Planner.BuildPlan(src, New OrganizeOptions With {
            .DestinationRoot = dest}, DateTime.Now)
        Planner.ApplyExclusions(plan, New List(Of String) From {
            Path.Combine(src, "keep.png")})
        Dim keep = plan.First(Function(i) i.FileName = "keep.png")
        Check("除外 個別除外が反映", keep.Excluded AndAlso Not keep.IsMovable)
        CheckEqual("除外 表示ラベル", "除外(手動)", keep.ActionLabel)
        Check("除外 移動可能は1件", Planner.MovableCount(plan) = 1)
        Dim result = Executor.ExecutePlan(plan, journalDir)
        Check("除外 除外分は移動しない", result.MovedCount = 1 AndAlso
              File.Exists(Path.Combine(src, "keep.png")) AndAlso
              File.Exists(Path.Combine(dest, "文書", "move.pdf")))
        ' 除外を外せば再び対象になる
        Planner.ApplyExclusions(plan, New List(Of String)())
        Check("除外 解除で対象に戻る", Not keep.Excluded)
    End Sub

    ' ---------- 使用中除外・自動リネーム・再試行 ----------

    Private Sub TestInUseAndRetry(work As String)
        Dim src = Path.Combine(work, "inuse-src")
        Dim dest = Path.Combine(work, "inuse-dest")
        Dim journalDir = Path.Combine(work, "inuse-journal")
        Dim lockedPath = MakeFile(src, "locked.png", "locked")
        MakeFile(src, "free.pdf", "free")
        Using holder = File.Open(lockedPath, FileMode.Open, FileAccess.ReadWrite,
                                 FileShare.None)
            Check("使用中 ロック判定", FileSafety.IsInUse(lockedPath))
            Check("使用中 通常ファイルは対象",
                  Not FileSafety.IsInUse(Path.Combine(src, "free.pdf")))
            Dim plan = Planner.BuildPlan(src, New OrganizeOptions With {
                .DestinationRoot = dest}, DateTime.Now)
            Dim locked = plan.First(Function(i) i.FileName = "locked.png")
            Check("使用中 プレビューで除外",
                  locked.Action = PlanAction.SkipInUse AndAlso Not locked.IsMovable)
            Dim result = Executor.ExecutePlan(plan, journalDir,
                                              maxAttempts:=2,
                                              retryDelayMilliseconds:=10)
            Check("使用中 使用中は移動せず他は移動",
                  result.MovedCount = 1 AndAlso File.Exists(lockedPath))
        End Using
        Check("使用中 解放後は対象", Not FileSafety.IsInUse(lockedPath))
        Check("使用中 書き込み完了判定",
              FileSafety.IsWriteSettled(lockedPath, 10))
        Check("使用中 途中拡張子は未完了",
              Not FileSafety.IsWriteSettled(
                  MakeFile(src, "data.zip.crdownload", "partial"), 0))

        ' 実行時に同名が増えていたら自動リネームして再試行で成功する
        Dim src2 = Path.Combine(work, "retry-src")
        Dim dest2 = Path.Combine(work, "retry-dest")
        MakeFile(src2, "photo.png", "new")
        Dim plan2 = Planner.BuildPlan(src2, New OrganizeOptions With {
            .DestinationRoot = dest2}, DateTime.Now)
        MakeFile(Path.Combine(dest2, "画像"), "photo.png", "existing")
        Dim result2 = Executor.ExecutePlan(plan2, journalDir,
                                           maxAttempts:=3,
                                           retryDelayMilliseconds:=10)
        Check("再試行 同名は自動リネーム",
              result2.MovedCount = 1 AndAlso
              File.ReadAllText(Path.Combine(dest2, "画像", "photo (2).png")) = "new" AndAlso
              File.ReadAllText(Path.Combine(dest2, "画像", "photo.png")) = "existing")

        ' 使用中のまま実行したら再試行して失敗として残る(消えない)
        Dim src3 = Path.Combine(work, "retry2-src")
        Dim dest3 = Path.Combine(work, "retry2-dest")
        Dim locked2 = MakeFile(src3, "busy.png", "busy")
        Dim plan3 = Planner.BuildPlan(src3, New OrganizeOptions With {
            .DestinationRoot = dest3, .SkipInUseFiles = False}, DateTime.Now)
        Using holder = File.Open(locked2, FileMode.Open, FileAccess.ReadWrite,
                                 FileShare.None)
            Dim result3 = Executor.ExecutePlan(plan3, journalDir,
                                               maxAttempts:=2,
                                               retryDelayMilliseconds:=10)
            Check("再試行 使用中は失敗として残り消えない",
                  result3.MovedCount = 0 AndAlso result3.FailedCount = 1 AndAlso
                  result3.RetriedCount >= 1 AndAlso File.Exists(locked2))
        End Using
    End Sub

    ' ---------- 移動履歴とワンクリックUndo ----------

    Private Sub TestMoveHistory(work As String)
        Dim src = Path.Combine(work, "hist-src")
        Dim dest = Path.Combine(work, "hist-dest")
        Dim journalDir = Path.Combine(work, "hist-journal")
        MakeFile(src, "a.png", "a")
        Dim plan1 = Planner.BuildPlan(src, New OrganizeOptions With {
            .DestinationRoot = dest}, DateTime.Now)
        Dim result1 = Executor.ExecutePlan(plan1, journalDir)
        Threading.Thread.Sleep(20)
        MakeFile(src, "b.pdf", "b")
        Dim plan2 = Planner.BuildPlan(src, New OrganizeOptions With {
            .DestinationRoot = dest}, DateTime.Now)
        Dim result2 = Executor.ExecutePlan(plan2, journalDir)

        Dim history = Executor.ListJournals(journalDir)
        Check("履歴 2件を新しい順に一覧", history.Count = 2 AndAlso
              history(0).JournalPath = result2.JournalPath)
        Check("履歴 件数と対象フォルダ", history(0).EntryCount = 1 AndAlso
              history(0).SourceFolder = Path.GetFullPath(src) AndAlso
              Not history(0).IsFullyUndone)
        CheckEqual("履歴 最新は未Undo分", result2.JournalPath,
                   Executor.LatestJournalPath(journalDir))

        ' 履歴から選んでワンクリックで戻す
        Dim undo = Executor.Undo(history(0).JournalPath)
        Check("履歴 選んだ実行をUndo", undo.MovedCount = 1 AndAlso
              File.Exists(Path.Combine(src, "b.pdf")))
        Dim after = Executor.ListJournals(journalDir)
        Check("履歴 Undo済み表示", after(0).IsFullyUndone AndAlso
              after(0).UndoneAt <> "")
        CheckEqual("履歴 次の最新は前回分", result1.JournalPath,
                   Executor.LatestJournalPath(journalDir))
        ' 二重Undoは移動しない
        Dim again = Executor.Undo(history(0).JournalPath)
        Check("履歴 二重Undo防止", again.MovedCount = 0 AndAlso
              File.Exists(Path.Combine(src, "b.pdf")))
        Check("履歴 空フォルダは空一覧",
              Executor.ListJournals(Path.Combine(work, "no-journal-dir")).Count = 0)
    End Sub

    ' ---------- 移動+Undo ----------

    Private Sub TestExecuteAndUndo(work As String)
        Dim src = Path.Combine(work, "exec-src")
        Dim dest = Path.Combine(work, "exec-dest")
        Dim journalDir = Path.Combine(work, "journal")
        MakeFile(src, "photo.png", "image-data")
        MakeFile(src, "doc.pdf", "pdf-data")
        MakeFile(src, "song.mp3", "audio-data")

        Dim plan = Planner.BuildPlan(src, New OrganizeOptions With {
            .DestinationRoot = dest}, DateTime.Now)
        Dim result = Executor.ExecutePlan(plan, journalDir)
        Check("実行 3件移動", result.MovedCount = 3 AndAlso result.FailedCount = 0,
              $"(moved={result.MovedCount} failed={result.FailedCount})")
        Check("実行 移動先に実在", File.Exists(Path.Combine(dest, "画像", "photo.png")) AndAlso
              File.Exists(Path.Combine(dest, "文書", "doc.pdf")) AndAlso
              File.Exists(Path.Combine(dest, "音声", "song.mp3")))
        Check("実行 元は空(削除ではなく移動)",
              Directory.GetFiles(src).Length = 0)
        Check("実行 ジャーナル保存", File.Exists(result.JournalPath))
        CheckEqual("実行 最新ジャーナル取得", result.JournalPath,
                   Executor.LatestJournalPath(journalDir))
        Dim journal = Executor.LoadJournal(result.JournalPath)
        Check("実行 ジャーナル3件", journal.Entries.Count = 3)

        Dim undo = Executor.Undo(result.JournalPath)
        Check("Undo 3件復元", undo.MovedCount = 3 AndAlso undo.FailedCount = 0,
              $"(moved={undo.MovedCount} failed={undo.FailedCount})")
        Check("Undo 元の場所に戻る", File.Exists(Path.Combine(src, "photo.png")) AndAlso
              File.ReadAllText(Path.Combine(src, "photo.png")) = "image-data")
        Check("Undo 移動先から消える",
              Not File.Exists(Path.Combine(dest, "画像", "photo.png")))
    End Sub

    ' ---------- 同名衝突 ----------

    Private Sub TestCollision(work As String)
        Dim src = Path.Combine(work, "col-src")
        Dim dest = Path.Combine(work, "col-dest")
        Dim journalDir = Path.Combine(work, "col-journal")
        MakeFile(src, "photo.png", "new")
        MakeFile(Path.Combine(dest, "画像"), "photo.png", "old")
        MakeFile(Path.Combine(dest, "画像"), "photo (2).png", "old2")

        ' 連番付与
        Dim plan = Planner.BuildPlan(src, New OrganizeOptions With {
            .DestinationRoot = dest,
            .Collision = CollisionPolicy.RenameSequential}, DateTime.Now)
        CheckEqual("衝突 連番(3)が付く",
                   Path.Combine(dest, "画像", "photo (3).png"), plan(0).DestinationPath)
        Dim result = Executor.ExecutePlan(plan, journalDir)
        Check("衝突 連番で移動", result.MovedCount = 1 AndAlso
              File.ReadAllText(Path.Combine(dest, "画像", "photo (3).png")) = "new")
        Check("衝突 既存ファイルは上書きされない",
              File.ReadAllText(Path.Combine(dest, "画像", "photo.png")) = "old")

        ' Undo時に元の場所へ同名が増えていた場合
        MakeFile(src, "photo.png", "another")
        Dim undo = Executor.Undo(result.JournalPath)
        Check("衝突 Undoは連番で戻す", undo.MovedCount = 1 AndAlso
              File.Exists(Path.Combine(src, "photo (2).png")) AndAlso
              File.ReadAllText(Path.Combine(src, "photo.png")) = "another")

        ' スキップ
        Dim src2 = Path.Combine(work, "col2-src")
        MakeFile(src2, "photo.png", "new2")
        Dim skipPlan = Planner.BuildPlan(src2, New OrganizeOptions With {
            .DestinationRoot = dest, .Collision = CollisionPolicy.Skip}, DateTime.Now)
        Check("衝突 スキップ選択", skipPlan(0).Action = PlanAction.SkipCollision)
        Dim skipResult = Executor.ExecutePlan(skipPlan, journalDir)
        Check("衝突 スキップ実行は移動0件", skipResult.MovedCount = 0 AndAlso
              File.Exists(Path.Combine(src2, "photo.png")))
    End Sub

    ' ---------- 異常入力 ----------

    Private Sub TestInvalidInput(work As String)
        Dim dest = Path.Combine(work, "invalid-dest")
        Check("異常 対象フォルダ空は例外", ThrowsArgument(
            Sub() Planner.BuildPlan("", New OrganizeOptions With {.DestinationRoot = dest}, DateTime.Now)))
        Check("異常 分類先空は例外", ThrowsArgument(
            Sub() Planner.BuildPlan(work, New OrganizeOptions(), DateTime.Now)))
        Check("異常 経過日数マイナスは例外", ThrowsArgument(
            Sub() Planner.BuildPlan(work, New OrganizeOptions With {
                .DestinationRoot = dest, .MinAgeDays = -1}, DateTime.Now)))
        Dim missingThrew = False
        Try
            Planner.BuildPlan(Path.Combine(work, "no-such-folder"),
                              New OrganizeOptions With {.DestinationRoot = dest}, DateTime.Now)
        Catch ex As DirectoryNotFoundException
            missingThrew = True
        End Try
        Check("異常 存在しない対象フォルダは例外", missingThrew)
        Dim undoThrew = False
        Try
            Executor.Undo(Path.Combine(work, "no-journal.json"))
        Catch ex As FileNotFoundException
            undoThrew = True
        End Try
        Check("異常 存在しないジャーナルUndoは例外", undoThrew)
        CheckEqual("異常 ジャーナルなしは空文字", "",
                   Executor.LatestJournalPath(Path.Combine(work, "no-dir")))
    End Sub

    Private Function ThrowsArgument(action As Action) As Boolean
        Try
            action()
            Return False
        Catch ex As ArgumentException
            Return True
        End Try
    End Function

    ' ---------- 設定・版 ----------

    Private Sub TestSettings(outputDir As String)
        Dim path = IO.Path.Combine(outputDir, "settings-test.json")
        SettingsStore.Save(path, New AppSettings With {
            .SourceFolder = "C:\Sample\Downloads", .DestinationRoot = "D:\Sample\Sorted",
            .GroupByYearMonth = True, .Collision = 1, .MinAgeDays = 14,
            .ExtensionRules = New List(Of ExtensionRule) From {
                New ExtensionRule With {.Extension = ".psd",
                                        .DestinationSubfolder = "デザイン素材"}}})
        Dim loaded = SettingsStore.Load(path)
        Check("設定 保存往復", loaded.SourceFolder = "C:\Sample\Downloads" AndAlso
              loaded.DestinationRoot = "D:\Sample\Sorted" AndAlso
              loaded.GroupByYearMonth AndAlso loaded.Collision = 1 AndAlso
              loaded.MinAgeDays = 14 AndAlso loaded.ExtensionRules.Count = 1 AndAlso
              loaded.ExtensionRules(0).DestinationSubfolder = "デザイン素材")
        File.WriteAllText(path, "{broken json", New UTF8Encoding(False))
        Dim fallback = SettingsStore.Load(path)
        Check("設定 壊れたJSONは既定値", fallback IsNot Nothing AndAlso fallback.MinAgeDays = 0)
    End Sub

    Private Sub TestEditionGates()
        Check("版 無料版である", EditionGate.Current = Edition.Free AndAlso Not EditionGate.IsPro)
        Check("版 対象フォルダ上限1", EditionGate.MaxSourceFolders = 1)
        Check("版 プレビューとUndoは可", EditionGate.CanPreview AndAlso EditionGate.CanUndo)
        Check("版 拡張子ルールと移動履歴は両版",
              EditionGate.CanExtensionRules AndAlso EditionGate.CanMoveHistory)
        Check("版 監視・ルール・重複・履歴は有料版のみ",
              Not EditionGate.CanWatchFolder AndAlso Not EditionGate.CanCustomRules AndAlso
              Not EditionGate.CanDuplicateDetect AndAlso Not EditionGate.CanHistory)
    End Sub

    Private Sub TestSamples(outputDir As String)
        Dim sample = Path.Combine(outputDir, "sample-plan.txt")
        Dim sb As New StringBuilder()
        sb.AppendLine("ダウンロードお片付け プレビュー例(架空のサンプル)")
        sb.AppendLine("対象フォルダ: C:\Users\sample\Downloads")
        sb.AppendLine("分類先フォルダ: C:\Users\sample\Downloads")
        sb.AppendLine("photo.png -> 画像\photo.png (移動)")
        sb.AppendLine("movie.mp4 -> 動画\movie.mp4 (移動)")
        sb.AppendLine("report.pdf -> 文書\report.pdf (移動)")
        sb.AppendLine("setup.msi -> インストーラー\setup.msi (移動)")
        sb.AppendLine("data.zip.crdownload -> (スキップ: ダウンロード途中)")
        File.WriteAllText(sample, sb.ToString(), New UTF8Encoding(False))
        Check("サンプル 生成", File.Exists(sample))
    End Sub

End Module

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
        TestPlan(work)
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
            .GroupByYearMonth = True, .Collision = 1, .MinAgeDays = 14})
        Dim loaded = SettingsStore.Load(path)
        Check("設定 保存往復", loaded.SourceFolder = "C:\Sample\Downloads" AndAlso
              loaded.DestinationRoot = "D:\Sample\Sorted" AndAlso
              loaded.GroupByYearMonth AndAlso loaded.Collision = 1 AndAlso
              loaded.MinAgeDays = 14)
        File.WriteAllText(path, "{broken json", New UTF8Encoding(False))
        Dim fallback = SettingsStore.Load(path)
        Check("設定 壊れたJSONは既定値", fallback IsNot Nothing AndAlso fallback.MinAgeDays = 0)
    End Sub

    Private Sub TestEditionGates()
        Check("版 無料版である", EditionGate.Current = Edition.Free AndAlso Not EditionGate.IsPro)
        Check("版 対象フォルダ上限1", EditionGate.MaxSourceFolders = 1)
        Check("版 プレビューとUndoは可", EditionGate.CanPreview AndAlso EditionGate.CanUndo)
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

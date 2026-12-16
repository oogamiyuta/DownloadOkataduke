Imports System.IO
Imports System.Text
Imports System.Text.Json

''' <summary>ジャーナル(実行記録)の1件。Undoはこれを逆順にたどる。</summary>
Public Class JournalEntry
    Public Property SourcePath As String = ""
    Public Property DestinationPath As String = ""
    ''' <summary>Undoで元の場所へ戻し済みか(二重Undo防止)。</summary>
    Public Property Undone As Boolean = False
End Class

''' <summary>1回の実行分のジャーナル。</summary>
Public Class Journal
    Public Property ExecutedAt As String = ""
    ''' <summary>対象フォルダ(履歴表示用)。</summary>
    Public Property SourceFolder As String = ""
    ''' <summary>Undoが完了した日時(空=未Undo)。</summary>
    Public Property UndoneAt As String = ""
    Public Property Entries As New List(Of JournalEntry)()
End Class

''' <summary>移動履歴の一覧表示用サマリー。</summary>
Public Class JournalSummary
    Public Property JournalPath As String = ""
    Public Property ExecutedAt As String = ""
    Public Property SourceFolder As String = ""
    Public Property EntryCount As Integer
    Public Property UndoneCount As Integer
    Public Property UndoneAt As String = ""
    Public ReadOnly Property IsFullyUndone As Boolean
        Get
            Return EntryCount > 0 AndAlso UndoneCount >= EntryCount
        End Get
    End Property
    Public ReadOnly Property DisplayText As String
        Get
            Dim state = If(IsFullyUndone, "元に戻し済み",
                           If(UndoneCount > 0, $"一部戻し済み({UndoneCount}/{EntryCount})",
                              "元に戻せます"))
            Return $"{ExecutedAt}  {EntryCount}件  {state}  {SourceFolder}"
        End Get
    End Property
End Class

''' <summary>実行・Undoの結果。</summary>
Public Class ExecuteResult
    Public Property MovedCount As Integer
    Public Property SkippedCount As Integer
    Public Property FailedCount As Integer
    ''' <summary>使用中・同名衝突などで再試行した回数。</summary>
    Public Property RetriedCount As Integer
    Public Property JournalPath As String = ""
    Public Property Messages As New List(Of String)()
End Class

''' <summary>
''' 計画の実行とUndo。移動のみで削除はしない。
''' 実行前にジャーナル(JSON)を書き、途中で失敗しても
''' 移動済み分をUndoできるようにする。
''' </summary>
Public Module Executor

    Private ReadOnly JsonOptions As New JsonSerializerOptions With {
        .WriteIndented = True,
        .Encoder = Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping}

    ''' <summary>既定のジャーナル置き場(%AppData%\DownloadOkataduke\journal)。</summary>
    Public Function DefaultJournalDir() As String
        Return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "DownloadOkataduke", "journal")
    End Function

    ''' <summary>
    ''' プレビュー計画の Move 行だけを実際に移動する。
    ''' 移動先に同名が増えていた場合は上書きせず連番を付ける。
    ''' </summary>
    Public Function ExecutePlan(plan As List(Of PlanItem), journalDir As String,
                                Optional maxAttempts As Integer = 3,
                                Optional retryDelayMilliseconds As Integer = 500) As ExecuteResult
        If plan Is Nothing Then Throw New ArgumentNullException(NameOf(plan))
        If String.IsNullOrWhiteSpace(journalDir) Then
            Throw New ArgumentException("ジャーナルの保存先が指定されていません。", NameOf(journalDir))
        End If
        If maxAttempts < 1 Then maxAttempts = 1

        Dim result As New ExecuteResult()
        Dim firstMovable = plan.FirstOrDefault(Function(p) p.IsMovable)
        Dim journal As New Journal With {
            .ExecutedAt = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"),
            .SourceFolder = If(firstMovable Is Nothing, "",
                               Path.GetDirectoryName(firstMovable.SourcePath))}
        Directory.CreateDirectory(journalDir)
        Dim journalPath = Path.Combine(journalDir,
            $"journal-{DateTime.Now:yyyyMMdd-HHmmss-fff}.json")
        result.JournalPath = journalPath
        ' 移動を始める前に空のジャーナルを置き、1件ごとに追記保存する
        SaveJournal(journalPath, journal)

        For Each item In plan
            If Not item.IsMovable Then
                result.SkippedCount += 1
                Continue For
            End If
            Dim movedDest As String = Nothing
            Dim lastError As String = ""
            For attempt = 1 To maxAttempts
                Try
                    If Not File.Exists(item.SourcePath) Then
                        lastError = $"見つかりません: {item.FileName}"
                        Exit For
                    End If
                    If FileSafety.IsInUse(item.SourcePath) Then
                        Throw New IOException("使用中・書き込み途中です")
                    End If
                    Dim destDir = Path.GetDirectoryName(item.DestinationPath)
                    Directory.CreateDirectory(destDir)
                    Dim dest = item.DestinationPath
                    If File.Exists(dest) Then
                        ' プレビュー後に同名が増えていたら上書きせず自動リネーム
                        dest = Planner.MakeSequentialPath(dest)
                    End If
                    File.Move(item.SourcePath, dest)
                    movedDest = dest
                    Exit For
                Catch ex As Exception When TypeOf ex Is IOException OrElse
                                           TypeOf ex Is UnauthorizedAccessException
                    lastError = $"{item.FileName}: {ex.Message}"
                    If attempt < maxAttempts Then
                        result.RetriedCount += 1
                        If retryDelayMilliseconds > 0 Then
                            Threading.Thread.Sleep(retryDelayMilliseconds)
                        End If
                    End If
                Catch ex As Exception
                    lastError = $"{item.FileName}: {ex.Message}"
                    Exit For
                End Try
            Next
            If movedDest IsNot Nothing Then
                journal.Entries.Add(New JournalEntry With {
                    .SourcePath = item.SourcePath, .DestinationPath = movedDest})
                SaveJournal(journalPath, journal)
                result.MovedCount += 1
            Else
                result.FailedCount += 1
                result.Messages.Add(
                    If(String.IsNullOrEmpty(lastError),
                       $"{item.FileName}: 移動できませんでした", lastError) &
                    If(maxAttempts > 1, $"({maxAttempts}回再試行しました。終わってから再実行してください)", ""))
            End If
        Next
        Return result
    End Function

    ''' <summary>
    ''' ジャーナルを逆順にたどって元の場所へ戻す。
    ''' 元の場所に同名がある場合は上書きせず連番を付ける。
    ''' </summary>
    Public Function Undo(journalPath As String) As ExecuteResult
        If String.IsNullOrWhiteSpace(journalPath) Then
            Throw New ArgumentException("ジャーナルが指定されていません。", NameOf(journalPath))
        End If
        If Not File.Exists(journalPath) Then
            Throw New FileNotFoundException($"ジャーナルが見つかりません: {journalPath}", journalPath)
        End If
        Dim journal = LoadJournal(journalPath)
        Dim result As New ExecuteResult With {.JournalPath = journalPath}
        If journal.Entries.Count > 0 AndAlso
           journal.Entries.All(Function(e) e.Undone) Then
            result.Messages.Add("この実行はすでに元に戻し済みです。")
            Return result
        End If
        For i = journal.Entries.Count - 1 To 0 Step -1
            Dim entry = journal.Entries(i)
            If entry.Undone Then
                result.SkippedCount += 1
                Continue For
            End If
            Try
                If Not File.Exists(entry.DestinationPath) Then
                    result.FailedCount += 1
                    result.Messages.Add($"移動先にファイルがありません: {entry.DestinationPath}")
                    Continue For
                End If
                Dim backDir = Path.GetDirectoryName(entry.SourcePath)
                Directory.CreateDirectory(backDir)
                Dim back = entry.SourcePath
                If File.Exists(back) Then
                    back = Planner.MakeSequentialPath(back)
                    result.Messages.Add(
                        $"元の場所に同名があったため連番で戻しました: {Path.GetFileName(back)}")
                End If
                File.Move(entry.DestinationPath, back)
                entry.Undone = True
                SaveJournal(journalPath, journal)
                result.MovedCount += 1
            Catch ex As Exception
                result.FailedCount += 1
                result.Messages.Add($"{entry.DestinationPath}: {ex.Message}")
            End Try
        Next
        If journal.Entries.Count > 0 AndAlso
           journal.Entries.All(Function(e) e.Undone) Then
            journal.UndoneAt = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss")
            SaveJournal(journalPath, journal)
        End If
        Return result
    End Function

    ''' <summary>
    ''' 移動履歴の一覧(新しい順)。壊れたジャーナルは読み飛ばす。
    ''' </summary>
    Public Function ListJournals(journalDir As String) As List(Of JournalSummary)
        Dim summaries As New List(Of JournalSummary)()
        If String.IsNullOrWhiteSpace(journalDir) OrElse
           Not Directory.Exists(journalDir) Then Return summaries
        For Each path In Directory.GetFiles(journalDir, "journal-*.json").
                                   OrderByDescending(Function(p) p,
                                                     StringComparer.OrdinalIgnoreCase)
            Try
                Dim journal = LoadJournal(path)
                summaries.Add(New JournalSummary With {
                    .JournalPath = path,
                    .ExecutedAt = journal.ExecutedAt,
                    .SourceFolder = journal.SourceFolder,
                    .EntryCount = journal.Entries.Count,
                    .UndoneCount = Enumerable.Count(journal.Entries,
                                                    Function(e) e.Undone),
                    .UndoneAt = journal.UndoneAt})
            Catch
                ' 壊れた履歴は一覧に出さない
            End Try
        Next
        Return summaries
    End Function

    ''' <summary>ジャーナル置き場で一番新しいジャーナルのパス(なければ空)。</summary>
    Public Function LatestJournalPath(journalDir As String) As String
        Dim latest = ListJournals(journalDir).
            FirstOrDefault(Function(j) j.EntryCount > 0 AndAlso Not j.IsFullyUndone)
        Return If(latest Is Nothing, "", latest.JournalPath)
    End Function

    Public Sub SaveJournal(path As String, journal As Journal)
        File.WriteAllText(path, JsonSerializer.Serialize(journal, JsonOptions),
                          New UTF8Encoding(False))
    End Sub

    Public Function LoadJournal(path As String) As Journal
        Dim json = File.ReadAllText(path, Encoding.UTF8)
        Dim journal = JsonSerializer.Deserialize(Of Journal)(json, JsonOptions)
        If journal Is Nothing Then journal = New Journal()
        If journal.Entries Is Nothing Then journal.Entries = New List(Of JournalEntry)()
        Return journal
    End Function

End Module

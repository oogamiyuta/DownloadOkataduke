Imports System.IO
Imports System.Text
Imports System.Text.Json

''' <summary>ジャーナル(実行記録)の1件。Undoはこれを逆順にたどる。</summary>
Public Class JournalEntry
    Public Property SourcePath As String = ""
    Public Property DestinationPath As String = ""
End Class

''' <summary>1回の実行分のジャーナル。</summary>
Public Class Journal
    Public Property ExecutedAt As String = ""
    Public Property Entries As New List(Of JournalEntry)()
End Class

''' <summary>実行・Undoの結果。</summary>
Public Class ExecuteResult
    Public Property MovedCount As Integer
    Public Property SkippedCount As Integer
    Public Property FailedCount As Integer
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
    Public Function ExecutePlan(plan As List(Of PlanItem), journalDir As String) As ExecuteResult
        If plan Is Nothing Then Throw New ArgumentNullException(NameOf(plan))
        If String.IsNullOrWhiteSpace(journalDir) Then
            Throw New ArgumentException("ジャーナルの保存先が指定されていません。", NameOf(journalDir))
        End If

        Dim result As New ExecuteResult()
        Dim journal As New Journal With {
            .ExecutedAt = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss")}
        Directory.CreateDirectory(journalDir)
        Dim journalPath = Path.Combine(journalDir,
            $"journal-{DateTime.Now:yyyyMMdd-HHmmss-fff}.json")
        result.JournalPath = journalPath
        ' 移動を始める前に空のジャーナルを置き、1件ごとに追記保存する
        SaveJournal(journalPath, journal)

        For Each item In plan
            If item.Action <> PlanAction.Move Then
                result.SkippedCount += 1
                Continue For
            End If
            Try
                If Not File.Exists(item.SourcePath) Then
                    result.FailedCount += 1
                    result.Messages.Add($"見つかりません: {item.FileName}")
                    Continue For
                End If
                Dim destDir = Path.GetDirectoryName(item.DestinationPath)
                Directory.CreateDirectory(destDir)
                Dim dest = item.DestinationPath
                If File.Exists(dest) Then
                    dest = Planner.MakeSequentialPath(dest)
                End If
                File.Move(item.SourcePath, dest)
                journal.Entries.Add(New JournalEntry With {
                    .SourcePath = item.SourcePath, .DestinationPath = dest})
                SaveJournal(journalPath, journal)
                result.MovedCount += 1
            Catch ex As Exception
                result.FailedCount += 1
                result.Messages.Add($"{item.FileName}: {ex.Message}")
            End Try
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
        For i = journal.Entries.Count - 1 To 0 Step -1
            Dim entry = journal.Entries(i)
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
                result.MovedCount += 1
            Catch ex As Exception
                result.FailedCount += 1
                result.Messages.Add($"{entry.DestinationPath}: {ex.Message}")
            End Try
        Next
        Return result
    End Function

    ''' <summary>ジャーナル置き場で一番新しいジャーナルのパス(なければ空)。</summary>
    Public Function LatestJournalPath(journalDir As String) As String
        If String.IsNullOrWhiteSpace(journalDir) OrElse Not Directory.Exists(journalDir) Then
            Return ""
        End If
        Dim latest = Directory.GetFiles(journalDir, "journal-*.json").
            OrderByDescending(Function(p) p, StringComparer.OrdinalIgnoreCase).
            FirstOrDefault()
        Return If(latest, "")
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

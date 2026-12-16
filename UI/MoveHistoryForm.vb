Imports System.IO
Imports System.ComponentModel
Imports System.Windows.Forms

''' <summary>
''' 移動履歴の一覧とワンクリックUndo(無料版・有料版共通の考え方)。
''' 選んだ実行記録をそのまま元の場所へ戻せる。削除はしない。
''' </summary>
Public Class MoveHistoryForm
    Inherits Form

    Private ReadOnly _list As New ListView()
    Private ReadOnly _undoButton As New Button()
    Private ReadOnly _journalDir As String

    ''' <summary>Undoを実行したら True(呼び出し側で再プレビューする)。</summary>
    <DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)>
    Public Property DidUndo As Boolean = False

    Public Sub New(Optional journalDir As String = Nothing)
        _journalDir = If(String.IsNullOrWhiteSpace(journalDir),
                         Executor.DefaultJournalDir(), journalDir)
        Text = "移動履歴"
        Width = 860
        Height = 480
        StartPosition = FormStartPosition.CenterParent

        _list.Dock = DockStyle.Fill
        _list.View = View.Details
        _list.FullRowSelect = True
        _list.GridLines = True
        _list.Columns.Add("実行日時", 170)
        _list.Columns.Add("件数", 70)
        _list.Columns.Add("状態", 160)
        _list.Columns.Add("対象フォルダ", 380)
        AddHandler _list.SelectedIndexChanged,
            Sub(sender, e) UpdateUndoButton()

        Dim buttons As New FlowLayoutPanel With {
            .Dock = DockStyle.Bottom, .AutoSize = True, .Padding = New Padding(10)}
        _undoButton.Text = "選んだ実行を元に戻す"
        _undoButton.AutoSize = True
        _undoButton.Enabled = False
        AddHandler _undoButton.Click, AddressOf OnUndoSelected
        buttons.Controls.Add(_undoButton)
        Dim closeButton As New Button With {.Text = "閉じる", .AutoSize = True,
                                            .DialogResult = DialogResult.OK}
        buttons.Controls.Add(closeButton)
        CancelButton = closeButton

        Controls.Add(_list)
        Controls.Add(buttons)
        Reload()
    End Sub

    Private Sub Reload()
        _list.BeginUpdate()
        _list.Items.Clear()
        For Each summary In Executor.ListJournals(_journalDir)
            Dim row As New ListViewItem(summary.ExecutedAt)
            row.SubItems.Add(summary.EntryCount.ToString())
            row.SubItems.Add(If(summary.IsFullyUndone, "元に戻し済み",
                                If(summary.UndoneCount > 0,
                                   $"一部戻し済み({summary.UndoneCount}/{summary.EntryCount})",
                                   "元に戻せます")))
            row.SubItems.Add(summary.SourceFolder)
            row.Tag = summary
            If summary.IsFullyUndone OrElse summary.EntryCount = 0 Then
                row.ForeColor = Drawing.Color.Gray
            End If
            _list.Items.Add(row)
        Next
        _list.EndUpdate()
        UpdateUndoButton()
    End Sub

    Private Function SelectedSummary() As JournalSummary
        If _list.SelectedItems.Count = 0 Then Return Nothing
        Return TryCast(_list.SelectedItems(0).Tag, JournalSummary)
    End Function

    Private Sub UpdateUndoButton()
        Dim summary = SelectedSummary()
        _undoButton.Enabled = summary IsNot Nothing AndAlso
                              summary.EntryCount > 0 AndAlso
                              Not summary.IsFullyUndone
    End Sub

    Private Sub OnUndoSelected(sender As Object, e As EventArgs)
        Dim summary = SelectedSummary()
        If summary Is Nothing Then Return
        Dim answer = MessageBox.Show(
            $"{summary.ExecutedAt} の実行({summary.EntryCount}件)を元の場所へ戻しますか?{vbLf}" &
            "元の場所に同名ファイルがある場合は連番を付けて戻します(上書きしません)。",
            "元に戻す", MessageBoxButtons.YesNo, MessageBoxIcon.Question)
        If answer <> DialogResult.Yes Then Return
        Try
            Dim result = Executor.Undo(summary.JournalPath)
            DidUndo = result.MovedCount > 0
            MessageBox.Show(
                $"元に戻しました: {result.MovedCount}件 / 失敗 {result.FailedCount}件" &
                If(result.Messages.Count > 0,
                   vbLf & String.Join(vbLf, result.Messages.Take(20)), ""),
                "元に戻す結果", MessageBoxButtons.OK,
                If(result.FailedCount > 0, MessageBoxIcon.Warning,
                   MessageBoxIcon.Information))
            Reload()
        Catch ex As Exception
            MessageBox.Show(ex.Message, "元に戻せません",
                            MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Sub

End Class

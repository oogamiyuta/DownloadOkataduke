Imports System.IO
Imports System.Windows.Forms

''' <summary>
''' 無料版のメイン画面。対象フォルダ1か所をプレビューしてから移動する。
''' プレビューなしでは実行できない。削除は行わない。
''' </summary>
Public Class MainForm
    Inherits Form

    Private ReadOnly _sourceBox As New TextBox()
    Private ReadOnly _destBox As New TextBox()
    Private ReadOnly _groupCheck As New CheckBox()
    Private ReadOnly _collisionCombo As New ComboBox()
    Private ReadOnly _minAgeBox As New NumericUpDown()
    Private ReadOnly _previewButton As New Button()
    Private ReadOnly _executeButton As New Button()
    Private ReadOnly _undoButton As New Button()
    Private ReadOnly _list As New ListView()
    Private ReadOnly _status As New Label()

    Private _plan As List(Of PlanItem)
    Private _extensionRules As New List(Of ExtensionRule)()
    Private _updatingChecks As Boolean = False

    Public Sub New()
        Text = $"ダウンロードお片付け ({EditionGate.DisplayName})"
        Width = 980
        Height = 640
        MinimumSize = New Drawing.Size(760, 480)
        StartPosition = FormStartPosition.CenterScreen

        Dim settings = SettingsStore.Load(SettingsStore.DefaultSettingsPath())
        _sourceBox.Text = If(String.IsNullOrWhiteSpace(settings.SourceFolder),
                             SettingsStore.DefaultDownloadsFolder(), settings.SourceFolder)
        _destBox.Text = If(String.IsNullOrWhiteSpace(settings.DestinationRoot),
                           _sourceBox.Text, settings.DestinationRoot)
        _extensionRules = ExtensionRuleEngine.CloneRules(settings.ExtensionRules)
        _groupCheck.Checked = settings.GroupByYearMonth
        _minAgeBox.Value = Math.Max(0, Math.Min(3650, settings.MinAgeDays))

        Dim top As New TableLayoutPanel With {
            .Dock = DockStyle.Top, .AutoSize = True,
            .ColumnCount = 3, .Padding = New Padding(8)}
        top.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        top.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        top.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))

        top.Controls.Add(New Label With {.Text = "対象フォルダ", .AutoSize = True,
                                         .Anchor = AnchorStyles.Left}, 0, 0)
        _sourceBox.Dock = DockStyle.Fill
        top.Controls.Add(_sourceBox, 1, 0)
        top.Controls.Add(MakeBrowseButton(_sourceBox), 2, 0)

        top.Controls.Add(New Label With {.Text = "分類先フォルダ", .AutoSize = True,
                                         .Anchor = AnchorStyles.Left}, 0, 1)
        _destBox.Dock = DockStyle.Fill
        top.Controls.Add(_destBox, 1, 1)
        top.Controls.Add(MakeBrowseButton(_destBox), 2, 1)

        Dim options As New FlowLayoutPanel With {
            .Dock = DockStyle.Top, .AutoSize = True, .Padding = New Padding(8, 0, 8, 4)}
        _groupCheck.Text = "更新年月のサブフォルダを作る(例: 画像\2026-12)"
        _groupCheck.AutoSize = True
        options.Controls.Add(_groupCheck)
        options.Controls.Add(New Label With {.Text = "  同名ファイル:", .AutoSize = True})
        _collisionCombo.DropDownStyle = ComboBoxStyle.DropDownList
        _collisionCombo.Items.AddRange(New Object() {"連番を付けて移動", "移動しない(スキップ)"})
        _collisionCombo.SelectedIndex = If(settings.Collision = 1, 1, 0)
        _collisionCombo.Width = 190
        options.Controls.Add(_collisionCombo)
        options.Controls.Add(New Label With {.Text = "  更新から", .AutoSize = True})
        _minAgeBox.Minimum = 0
        _minAgeBox.Maximum = 3650
        _minAgeBox.Width = 70
        options.Controls.Add(_minAgeBox)
        options.Controls.Add(New Label With {.Text = "日以上経過したファイルだけ対象(0=すべて)",
                                             .AutoSize = True})

        Dim buttons As New FlowLayoutPanel With {
            .Dock = DockStyle.Top, .AutoSize = True, .Padding = New Padding(8, 0, 8, 4)}
        _previewButton.Text = "プレビュー"
        _previewButton.AutoSize = True
        AddHandler _previewButton.Click, AddressOf OnPreview
        buttons.Controls.Add(_previewButton)
        _executeButton.Text = "実行(移動する)"
        _executeButton.AutoSize = True
        _executeButton.Enabled = False
        AddHandler _executeButton.Click, AddressOf OnExecute
        buttons.Controls.Add(_executeButton)
        _undoButton.Text = "直前の実行を元に戻す"
        _undoButton.AutoSize = True
        AddHandler _undoButton.Click, AddressOf OnUndo
        buttons.Controls.Add(_undoButton)
        Dim historyButton As New Button With {.Text = "移動履歴", .AutoSize = True}
        AddHandler historyButton.Click, AddressOf OnShowHistory
        buttons.Controls.Add(historyButton)
        Dim ruleButton As New Button With {.Text = "拡張子ルール設定", .AutoSize = True}
        AddHandler ruleButton.Click, AddressOf OnEditExtensionRules
        buttons.Controls.Add(ruleButton)
        If Not EditionGate.IsPro Then
            Dim proButton As New Button With {
                .Text = "有料版のご案内", .AutoSize = True}
            AddHandler proButton.Click,
                Sub(sender, e) MessageBox.Show(
                    "有料版では次の機能が使えます。" & vbLf &
                    "・フォルダ監視による自動分類" & vbLf &
                    "・カスタムルール(名前パターン・経過日数)と分類ルールプロファイル" & vbLf &
                    "・重複ファイル検出(サイズ+ハッシュ)" & vbLf &
                    "・複数対象フォルダ、実行履歴" & vbLf & vbLf &
                    "BOOTHで販売予定です。",
                    "有料版のご案内", MessageBoxButtons.OK, MessageBoxIcon.Information)
            buttons.Controls.Add(proButton)
        End If

        _list.Dock = DockStyle.Fill
        _list.View = View.Details
        _list.FullRowSelect = True
        _list.GridLines = True
        _list.CheckBoxes = True
        AddHandler _list.ItemCheck, AddressOf OnItemCheck
        _list.Columns.Add("ファイル名", 260)
        _list.Columns.Add("分類", 110)
        _list.Columns.Add("移動先", 340)
        _list.Columns.Add("サイズ", 90)
        _list.Columns.Add("更新日時", 130)
        _list.Columns.Add("扱い", 170)

        _status.Dock = DockStyle.Bottom
        _status.AutoSize = True
        _status.Padding = New Padding(8, 4, 8, 8)
        _status.Text = "対象フォルダを選んで「プレビュー」を押してください。ファイルは削除されません。"

        Controls.Add(_list)
        Controls.Add(buttons)
        Controls.Add(options)
        Controls.Add(top)
        Controls.Add(_status)

        AddHandler FormClosing, AddressOf HandleFormClosing
    End Sub

    Private Function MakeBrowseButton(target As TextBox) As Button
        Dim button As New Button With {.Text = "参照...", .AutoSize = True}
        AddHandler button.Click,
            Sub(sender, e)
                Using dialog As New FolderBrowserDialog()
                    If Directory.Exists(target.Text) Then
                        dialog.SelectedPath = target.Text
                    End If
                    If dialog.ShowDialog(Me) = DialogResult.OK Then
                        target.Text = dialog.SelectedPath
                    End If
                End Using
            End Sub
        Return button
    End Function

    Private Function CurrentOptions() As OrganizeOptions
        Return New OrganizeOptions With {
            .DestinationRoot = _destBox.Text.Trim(),
            .GroupByYearMonth = _groupCheck.Checked,
            .Collision = If(_collisionCombo.SelectedIndex = 1,
                            CollisionPolicy.Skip, CollisionPolicy.RenameSequential),
            .MinAgeDays = CInt(_minAgeBox.Value),
            .ExtensionRules = ExtensionRuleEngine.CloneRules(_extensionRules)}
    End Function

    Private Sub OnEditExtensionRules(sender As Object, e As EventArgs)
        Using form As New ExtensionRuleEditForm(_extensionRules)
            If form.ShowDialog(Me) = DialogResult.OK Then
                _extensionRules = ExtensionRuleEngine.CloneRules(form.Rules)
                SaveSettings()
                _status.Text = $"拡張子ルールを{_extensionRules.Count}件保存しました。" &
                               "「プレビュー」で反映を確認してください。"
            End If
        End Using
    End Sub

    Private Sub OnShowHistory(sender As Object, e As EventArgs)
        Using form As New MoveHistoryForm()
            form.ShowDialog(Me)
            If form.DidUndo Then OnPreview(sender, e)
        End Using
    End Sub

    Private Sub OnItemCheck(sender As Object, e As ItemCheckEventArgs)
        If _updatingChecks OrElse _plan Is Nothing Then Return
        Dim item = TryCast(_list.Items(e.Index).Tag, PlanItem)
        If item Is Nothing OrElse item.Action <> PlanAction.Move Then
            e.NewValue = CheckState.Unchecked
            Return
        End If
        item.Excluded = (e.NewValue = CheckState.Unchecked)
        BeginInvoke(Sub() RefreshExecuteState())
    End Sub

    Private Sub RefreshExecuteState()
        If _plan Is Nothing Then Return
        Dim moveCount = Planner.MovableCount(_plan)
        Dim excludedCount = Enumerable.Count(
            _plan, Function(p) p.Action = PlanAction.Move AndAlso p.Excluded)
        _executeButton.Enabled = moveCount > 0
        _status.Text = $"プレビュー: 移動 {moveCount}件" &
                       If(excludedCount > 0, $" / 手動除外 {excludedCount}件", "") &
                       $" / スキップ {_plan.Count - moveCount - excludedCount}件。" &
                       "チェックを外すとそのファイルだけ除外できます。"
    End Sub

    Private Sub OnPreview(sender As Object, e As EventArgs)
        Try
            _plan = Planner.BuildPlan(_sourceBox.Text.Trim(), CurrentOptions(), DateTime.Now)
            ShowPlan(_plan)
            RefreshExecuteState()
        Catch ex As Exception
            _plan = Nothing
            _executeButton.Enabled = False
            MessageBox.Show(ex.Message, "プレビューできません",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning)
        End Try
    End Sub

    Private Sub ShowPlan(plan As List(Of PlanItem))
        _updatingChecks = True
        _list.BeginUpdate()
        _list.Items.Clear()
        For Each item In plan
            Dim row As New ListViewItem(item.FileName)
            row.Tag = item
            row.Checked = item.IsMovable
            row.SubItems.Add(item.Category)
            row.SubItems.Add(If(item.DestinationPath, ""))
            row.SubItems.Add(FormatSize(item.SizeBytes))
            row.SubItems.Add(item.LastWriteTime.ToString("yyyy-MM-dd HH:mm"))
            row.SubItems.Add(item.ActionLabel &
                             If(String.IsNullOrEmpty(item.Reason), "", $" - {item.Reason}"))
            If item.Action <> PlanAction.Move Then
                row.ForeColor = Drawing.Color.Gray
            End If
            _list.Items.Add(row)
        Next
        _list.EndUpdate()
        _updatingChecks = False
    End Sub

    Private Sub OnExecute(sender As Object, e As EventArgs)
        If _plan Is Nothing Then Return
        Dim moveCount = Planner.MovableCount(_plan)
        If moveCount = 0 Then Return
        Dim answer = MessageBox.Show(
            $"{moveCount}件のファイルを分類フォルダへ移動します。{vbLf}" &
            "削除はしません。実行後は「直前の実行を元に戻す」で戻せます。" & vbLf &
            "実行しますか?",
            "実行の確認", MessageBoxButtons.YesNo, MessageBoxIcon.Question)
        If answer <> DialogResult.Yes Then Return
        Try
            Dim result = Executor.ExecutePlan(_plan, Executor.DefaultJournalDir())
            _executeButton.Enabled = False
            _status.Text = $"実行しました: 移動 {result.MovedCount}件 / " &
                           $"スキップ {result.SkippedCount}件 / 失敗 {result.FailedCount}件"
            If result.Messages.Count > 0 Then
                MessageBox.Show(String.Join(vbLf, result.Messages.Take(20)),
                                "実行結果", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            End If
            OnPreview(sender, e)
        Catch ex As Exception
            MessageBox.Show(ex.Message, "実行できません",
                            MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Sub

    Private Sub OnUndo(sender As Object, e As EventArgs)
        Dim journalPath = Executor.LatestJournalPath(Executor.DefaultJournalDir())
        If String.IsNullOrEmpty(journalPath) Then
            MessageBox.Show("元に戻せる実行記録がありません。", "元に戻す",
                            MessageBoxButtons.OK, MessageBoxIcon.Information)
            Return
        End If
        Dim answer = MessageBox.Show(
            $"直前の実行({Path.GetFileName(journalPath)})を元に戻しますか?",
            "元に戻す", MessageBoxButtons.YesNo, MessageBoxIcon.Question)
        If answer <> DialogResult.Yes Then Return
        Try
            Dim result = Executor.Undo(journalPath)
            _status.Text = $"元に戻しました: {result.MovedCount}件 / 失敗 {result.FailedCount}件"
            If result.Messages.Count > 0 Then
                MessageBox.Show(String.Join(vbLf, result.Messages.Take(20)),
                                "元に戻す結果", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            End If
            OnPreview(sender, e)
        Catch ex As Exception
            MessageBox.Show(ex.Message, "元に戻せません",
                            MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Sub

    Private Sub SaveSettings()
        SettingsStore.Save(SettingsStore.DefaultSettingsPath(), New AppSettings With {
            .SourceFolder = _sourceBox.Text.Trim(),
            .DestinationRoot = _destBox.Text.Trim(),
            .GroupByYearMonth = _groupCheck.Checked,
            .Collision = _collisionCombo.SelectedIndex,
            .MinAgeDays = CInt(_minAgeBox.Value),
            .ExtensionRules = ExtensionRuleEngine.CloneRules(_extensionRules)})
    End Sub

    Private Sub HandleFormClosing(sender As Object, e As FormClosingEventArgs)
        SaveSettings()
    End Sub

    Public Shared Function FormatSize(bytes As Long) As String
        If bytes < 1024 Then Return $"{bytes} B"
        If bytes < 1024 * 1024 Then Return $"{bytes / 1024.0:0.0} KB"
        If bytes < 1024L * 1024 * 1024 Then Return $"{bytes / 1048576.0:0.0} MB"
        Return $"{bytes / 1073741824.0:0.00} GB"
    End Function

End Class

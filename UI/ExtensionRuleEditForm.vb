Imports System.ComponentModel
Imports System.Windows.Forms

''' <summary>
''' 拡張子ごとの振り分けルールの編集ダイアログ(無料版・有料版共通)。
''' 拡張子と移動先サブフォルダを編集し、保存は呼び出し側が行う。
''' </summary>
Public Class ExtensionRuleEditForm
    Inherits Form

    Private ReadOnly _grid As New DataGridView()

    <DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)>
    Public ReadOnly Property Rules As New List(Of ExtensionRule)()

    Public Sub New(existing As IEnumerable(Of ExtensionRule))
        Text = "拡張子ごとの振り分けルール"
        Width = 620
        Height = 520
        MinimumSize = New Drawing.Size(480, 380)
        StartPosition = FormStartPosition.CenterParent

        Dim hint As New Label With {
            .Text = "拡張子ごとに移動先サブフォルダを指定します(例: .psd -> デザイン素材)。" & vbLf &
                    "ルールにない拡張子は標準分類(画像/動画/音声/文書/圧縮/インストーラー/その他)になります。" & vbLf &
                    "チェックを外すと削除せず一時的に無効にできます。",
            .AutoSize = True, .Dock = DockStyle.Top, .Padding = New Padding(10, 8, 10, 4)}

        _grid.Dock = DockStyle.Fill
        _grid.AllowUserToAddRows = True
        _grid.AllowUserToDeleteRows = True
        _grid.AutoGenerateColumns = False
        _grid.Columns.Add(New DataGridViewCheckBoxColumn With {
            .Name = "Enabled", .HeaderText = "有効", .Width = 50})
        _grid.Columns.Add(New DataGridViewTextBoxColumn With {
            .Name = "Extension", .HeaderText = "拡張子(例: .png)", .Width = 150})
        _grid.Columns.Add(New DataGridViewTextBoxColumn With {
            .Name = "Destination", .HeaderText = "移動先サブフォルダ(例: 画像)",
            .AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill})

        Dim initial = ExtensionRuleEngine.CloneRules(existing)
        If initial.Count = 0 Then initial = ExtensionRuleEngine.DefaultRules()
        For Each rule In initial
            _grid.Rows.Add(rule.Enabled, rule.Extension, rule.DestinationSubfolder)
        Next

        Dim buttons As New FlowLayoutPanel With {
            .Dock = DockStyle.Bottom, .AutoSize = True,
            .Padding = New Padding(10)}
        Dim resetButton As New Button With {.Text = "標準に戻す", .AutoSize = True}
        AddHandler resetButton.Click,
            Sub(sender, e)
                _grid.Rows.Clear()
                For Each rule In ExtensionRuleEngine.DefaultRules()
                    _grid.Rows.Add(rule.Enabled, rule.Extension,
                                   rule.DestinationSubfolder)
                Next
            End Sub
        buttons.Controls.Add(resetButton)
        Dim clearButton As New Button With {.Text = "すべて消す(標準分類のみ)",
                                            .AutoSize = True}
        AddHandler clearButton.Click, Sub(sender, e) _grid.Rows.Clear()
        buttons.Controls.Add(clearButton)
        Dim okButton As New Button With {.Text = "保存", .AutoSize = True,
                                         .DialogResult = DialogResult.OK}
        AddHandler okButton.Click, AddressOf OnOk
        buttons.Controls.Add(okButton)
        Dim cancelButton As New Button With {.Text = "キャンセル", .AutoSize = True,
                                             .DialogResult = DialogResult.Cancel}
        buttons.Controls.Add(cancelButton)
        AcceptButton = okButton
        CancelButton = cancelButton

        Controls.Add(_grid)
        Controls.Add(hint)
        Controls.Add(buttons)
    End Sub

    Private Sub OnOk(sender As Object, e As EventArgs)
        _grid.EndEdit()
        Dim collected As New List(Of ExtensionRule)()
        For Each row As DataGridViewRow In _grid.Rows
            If row.IsNewRow Then Continue For
            Dim ext = Convert.ToString(row.Cells("Extension").Value)
            Dim dest = Convert.ToString(row.Cells("Destination").Value)
            If String.IsNullOrWhiteSpace(ext) AndAlso
               String.IsNullOrWhiteSpace(dest) Then Continue For
            Dim enabledValue = row.Cells("Enabled").Value
            collected.Add(New ExtensionRule With {
                .Enabled = enabledValue Is Nothing OrElse CBool(enabledValue),
                .Extension = ExtensionRuleEngine.NormalizeExtension(
                    If(ext, "")),
                .DestinationSubfolder = If(dest, "").Trim()})
        Next
        Dim errors = ExtensionRuleEngine.Validate(collected)
        If errors.Count > 0 Then
            MessageBox.Show(String.Join(vbLf, errors), "ルールを確認してください",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning)
            DialogResult = DialogResult.None
            Return
        End If
        Rules.Clear()
        Rules.AddRange(collected)
    End Sub

End Class

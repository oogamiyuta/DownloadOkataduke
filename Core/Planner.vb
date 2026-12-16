Imports System.IO

''' <summary>同名ファイルが移動先にあるときの扱い。</summary>
Public Enum CollisionPolicy
    ''' <summary>「名前 (2).ext」のように連番を付けて移動する。</summary>
    RenameSequential = 0
    ''' <summary>そのファイルは移動しない。</summary>
    Skip = 1
End Enum

''' <summary>プレビュー計画の各行の扱い。</summary>
Public Enum PlanAction
    Move = 0
    SkipCollision = 1
    SkipIncomplete = 2
    SkipTooNew = 3
    SkipAlreadyPlaced = 4
    ''' <summary>使用中・書き込み途中のため移動しない。</summary>
    SkipInUse = 5
End Enum

''' <summary>分類の条件。</summary>
Public Class OrganizeOptions
    ''' <summary>分類先フォルダ(この下に分類フォルダを作る)。</summary>
    Public Property DestinationRoot As String = ""
    ''' <summary>分類フォルダの下に更新年月のサブフォルダ(yyyy-MM)を作る。</summary>
    Public Property GroupByYearMonth As Boolean = False
    ''' <summary>同名衝突時の扱い。</summary>
    Public Property Collision As CollisionPolicy = CollisionPolicy.RenameSequential
    ''' <summary>更新からこの日数以上経過したファイルだけ対象にする(0=すべて)。</summary>
    Public Property MinAgeDays As Integer = 0
    ''' <summary>拡張子ごとの振り分けルール(標準分類より優先)。</summary>
    Public Property ExtensionRules As New List(Of ExtensionRule)()
    ''' <summary>使用中・書き込み途中のファイルをプレビューで除外するか。</summary>
    Public Property SkipInUseFiles As Boolean = True
End Class

''' <summary>プレビュー計画の1行。</summary>
Public Class PlanItem
    Public Property SourcePath As String = ""
    Public Property FileName As String = ""
    Public Property Category As String = ""
    Public Property DestinationPath As String = ""
    Public Property Action As PlanAction = PlanAction.Move
    Public Property Reason As String = ""
    Public Property SizeBytes As Long
    Public Property LastWriteTime As DateTime
    ''' <summary>プレビューでユーザーが個別に除外したか(実行時に移動しない)。</summary>
    Public Property Excluded As Boolean = False

    ''' <summary>実際に移動する行か(移動予定かつ除外されていない)。</summary>
    Public ReadOnly Property IsMovable As Boolean
        Get
            Return Action = PlanAction.Move AndAlso Not Excluded
        End Get
    End Property

    Public ReadOnly Property ActionLabel As String
        Get
            If Excluded AndAlso Action = PlanAction.Move Then Return "除外(手動)"
            Select Case Action
                Case PlanAction.Move : Return "移動"
                Case PlanAction.SkipCollision : Return "スキップ(同名あり)"
                Case PlanAction.SkipIncomplete : Return "スキップ(ダウンロード途中)"
                Case PlanAction.SkipTooNew : Return "スキップ(新しいファイル)"
                Case PlanAction.SkipAlreadyPlaced : Return "スキップ(移動先と同じ)"
                Case PlanAction.SkipInUse : Return "スキップ(使用中・書き込み途中)"
                Case Else : Return Action.ToString()
            End Select
        End Get
    End Property
End Class

''' <summary>
''' プレビュー計画の作成。ファイルは一切動かさず、
''' 「どこへ移動するか」だけを決める。削除は行わない。
''' 対象は対象フォルダ直下のファイルのみ(サブフォルダは触らない)。
''' </summary>
Public Module Planner

    ''' <summary>
    ''' 計画を作る。customSubfolder は有料版のカスタムルール用で、
    ''' ファイルごとに分類先サブフォルダ名を返せば標準分類より優先する
    ''' (Nothing を返したファイルは標準分類)。無料版では Nothing を渡す。
    ''' </summary>
    Public Function BuildPlan(sourceFolder As String,
                              options As OrganizeOptions,
                              now As DateTime,
                              Optional customSubfolder As Func(Of FileInfo, String) = Nothing) As List(Of PlanItem)
        If String.IsNullOrWhiteSpace(sourceFolder) Then
            Throw New ArgumentException("対象フォルダが指定されていません。", NameOf(sourceFolder))
        End If
        If options Is Nothing Then Throw New ArgumentNullException(NameOf(options))
        If String.IsNullOrWhiteSpace(options.DestinationRoot) Then
            Throw New ArgumentException("分類先フォルダが指定されていません。", NameOf(options))
        End If
        If options.MinAgeDays < 0 Then
            Throw New ArgumentException("経過日数は0以上で指定してください。", NameOf(options))
        End If
        If Not Directory.Exists(sourceFolder) Then
            Throw New DirectoryNotFoundException($"対象フォルダが見つかりません: {sourceFolder}")
        End If

        Dim destRoot = Path.GetFullPath(options.DestinationRoot.Trim())
        Dim plan As New List(Of PlanItem)()
        Dim reserved As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

        Dim files = New DirectoryInfo(sourceFolder).GetFiles().
            OrderBy(Function(f) f.Name, StringComparer.OrdinalIgnoreCase).ToList()

        For Each fi In files
            Dim item As New PlanItem With {
                .SourcePath = fi.FullName,
                .FileName = fi.Name,
                .SizeBytes = fi.Length,
                .LastWriteTime = fi.LastWriteTime}

            If Classifier.IsIncomplete(fi.Name) Then
                item.Category = Classifier.Classify(fi.Name)
                item.Action = PlanAction.SkipIncomplete
                item.Reason = "ダウンロード途中の可能性があるため移動しません"
                plan.Add(item)
                Continue For
            End If

            If options.SkipInUseFiles AndAlso FileSafety.IsInUse(fi.FullName) Then
                item.Category = Classifier.Classify(fi.Name)
                item.Action = PlanAction.SkipInUse
                item.Reason = "使用中・書き込み途中の可能性があるため移動しません(終わってから再プレビューしてください)"
                plan.Add(item)
                Continue For
            End If

            If options.MinAgeDays > 0 AndAlso
               fi.LastWriteTime > now.AddDays(-options.MinAgeDays) Then
                item.Category = Classifier.Classify(fi.Name)
                item.Action = PlanAction.SkipTooNew
                item.Reason = $"更新から{options.MinAgeDays}日未満のため対象外"
                plan.Add(item)
                Continue For
            End If

            Dim subfolder As String = Nothing
            If customSubfolder IsNot Nothing Then
                subfolder = customSubfolder(fi)
            End If
            If String.IsNullOrWhiteSpace(subfolder) Then
                subfolder = ExtensionRuleEngine.ResolveSubfolder(
                    fi.Name, options.ExtensionRules)
            End If
            If Not String.IsNullOrWhiteSpace(subfolder) AndAlso
               Not ExtensionRuleEngine.IsSafeSubfolder(subfolder) Then
                ' 絶対パスや「..」で分類先の外へ出る指定は使わず標準分類に戻す
                subfolder = Nothing
            End If
            If String.IsNullOrWhiteSpace(subfolder) Then
                subfolder = Classifier.Classify(fi.Name)
            Else
                subfolder = subfolder.Trim()
            End If
            item.Category = subfolder

            Dim destDir = Path.Combine(destRoot, subfolder)
            If options.GroupByYearMonth Then
                destDir = Path.Combine(destDir, fi.LastWriteTime.ToString("yyyy-MM"))
            End If
            Dim destPath = Path.Combine(destDir, fi.Name)

            If String.Equals(Path.GetFullPath(destPath), fi.FullName,
                             StringComparison.OrdinalIgnoreCase) Then
                item.DestinationPath = destPath
                item.Action = PlanAction.SkipAlreadyPlaced
                item.Reason = "すでに移動先にあるため移動しません"
                plan.Add(item)
                Continue For
            End If

            If File.Exists(destPath) OrElse reserved.Contains(destPath) Then
                If options.Collision = CollisionPolicy.Skip Then
                    item.DestinationPath = destPath
                    item.Action = PlanAction.SkipCollision
                    item.Reason = "移動先に同名ファイルがあるため移動しません"
                    plan.Add(item)
                    Continue For
                End If
                destPath = MakeSequentialPath(destPath, reserved)
                item.Reason = "同名ファイルがあるため連番を付けます"
            End If

            reserved.Add(destPath)
            item.DestinationPath = destPath
            item.Action = PlanAction.Move
            plan.Add(item)
        Next

        Return plan
    End Function

    ''' <summary>
    ''' プレビューで個別に除外されたファイル(元のフルパス)を計画に反映する。
    ''' 除外された移動予定は実行時に移動されない。
    ''' </summary>
    Public Sub ApplyExclusions(plan As List(Of PlanItem),
                               excludedSourcePaths As IEnumerable(Of String))
        If plan Is Nothing Then Return
        Dim excluded As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        If excludedSourcePaths IsNot Nothing Then
            For Each path In excludedSourcePaths
                If Not String.IsNullOrWhiteSpace(path) Then
                    excluded.Add(IO.Path.GetFullPath(path.Trim()))
                End If
            Next
        End If
        For Each item In plan
            item.Excluded = excluded.Contains(IO.Path.GetFullPath(item.SourcePath))
        Next
    End Sub

    ''' <summary>実際に移動する件数(除外を除く)。</summary>
    Public Function MovableCount(plan As List(Of PlanItem)) As Integer
        If plan Is Nothing Then Return 0
        Return Enumerable.Count(plan, Function(p) p.IsMovable)
    End Function

    ''' <summary>「名前 (2).ext」「名前 (3).ext」... の空きパスを返す。</summary>
    Public Function MakeSequentialPath(path As String,
                                       Optional reserved As HashSet(Of String) = Nothing) As String
        Dim dir = IO.Path.GetDirectoryName(path)
        Dim stem = IO.Path.GetFileNameWithoutExtension(path)
        Dim ext = IO.Path.GetExtension(path)
        Dim n = 2
        While True
            Dim candidate = IO.Path.Combine(dir, $"{stem} ({n}){ext}")
            If Not File.Exists(candidate) AndAlso
               (reserved Is Nothing OrElse Not reserved.Contains(candidate)) Then
                Return candidate
            End If
            n += 1
        End While
        Return path ' 到達しない
    End Function

End Module

' 無料版/有料版の出し分け(無料版ビルド)。
' 無料版: 対象フォルダ1か所の手動分類、標準分類、プレビュー、Undo、
' 分類先フォルダ指定、同名衝突の連番付与/スキップ選択。
' 有料版(BOOTHで販売予定): フォルダ監視による自動分類、カスタムルール、
' 重複ファイル検出、複数対象フォルダ、履歴。
' 有料版の実装はこのリポジトリには含まれず、無料版では案内表示のみ行う。
' 版はビルドで固定され、実行時の切替はない。

Public Enum Edition
    Free = 0
    Pro = 1
End Enum

Public Module EditionGate

    Public ReadOnly Property Current As Edition
        Get
            Return Edition.Free
        End Get
    End Property

    Public ReadOnly Property IsPro As Boolean
        Get
            Return False
        End Get
    End Property

    Public ReadOnly Property DisplayName As String
        Get
            Return "無料版"
        End Get
    End Property

    ''' <summary>対象フォルダの上限。0以下は無制限。</summary>
    Public ReadOnly Property MaxSourceFolders As Integer
        Get
            Return 1
        End Get
    End Property

    ' --- 無料版で使えるもの ---
    Public ReadOnly Property CanPreview As Boolean
        Get
            Return True
        End Get
    End Property

    Public ReadOnly Property CanUndo As Boolean
        Get
            Return True
        End Get
    End Property

    ''' <summary>拡張子ごとの振り分けルール編集(両版)。</summary>
    Public ReadOnly Property CanExtensionRules As Boolean
        Get
            Return True
        End Get
    End Property

    ''' <summary>移動履歴の一覧とワンクリックUndo(両版)。</summary>
    Public ReadOnly Property CanMoveHistory As Boolean
        Get
            Return True
        End Get
    End Property

    ' --- 有料版のみ(無料版では案内表示だけ) ---
    Public ReadOnly Property CanWatchFolder As Boolean
        Get
            Return False
        End Get
    End Property

    Public ReadOnly Property CanCustomRules As Boolean
        Get
            Return False
        End Get
    End Property

    Public ReadOnly Property CanDuplicateDetect As Boolean
        Get
            Return False
        End Get
    End Property

    Public ReadOnly Property CanHistory As Boolean
        Get
            Return False
        End Get
    End Property

End Module

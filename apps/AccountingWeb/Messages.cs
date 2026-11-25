/// <summary>
/// The host's messages for the learner, in Japanese and English. The register messages are in <see cref="Registers"/>.
/// </summary>
internal static class Messages
{
    // Requests
    public static readonly Text JsonContentType = new(
        "Content-Type に application/json を指定してください。", "Set Content-Type to application/json.");
    public static readonly Text ContentTypeCharset = new(
        "Content-Type の文字コードを確認してください。", "Check the character set in Content-Type.");
    public static readonly Text MissingData = new("入力データを確認してください。", "Check the submitted data.");
    public static readonly Text InvalidJson = new(
        "入力データの形式を確認してください。金額と回答は文字列で入力してください。",
        "Check the format of the submitted data. Send amounts and answers as strings.");
    public static readonly Text JournalTooLarge = new(
        "送信した仕訳データが大きすぎます。", "The submitted journal data is too large.");
    public static readonly Text UnknownNumberCulture = new(
        "数値の書式の設定が変わりました。ページを読み込み直してください。",
        "The number format setting has changed. Reload the page.");

    // Core
    public static readonly Text CoreBusy = new(
        "計算が混み合っています。少し待ってからもう一度お試しください。",
        "The calculation service is busy. Wait a moment and try again.");
    public static readonly Text CoreUnavailable = new(
        "計算サービスを利用できません。時間をおいてもう一度お試しください。",
        "The calculation service is unavailable. Try again later.");
    public static readonly Text CoreRejected = new(
        "入力をCoreが受け付けませんでした。内容を確認してください。",
        "Core did not accept the input. Check what you entered.");

    // Lessons and journals
    public static readonly Text UnknownLesson = new("指定されたレッスンが見つかりません。", "The lesson was not found.");
    public static readonly Text TooManyEntries = new("仕訳は100件まで入力できます。", "Enter at most 100 entries.");
    public static readonly Text InvalidEntryId = new(
        "仕訳IDは前後に空白のない1〜128文字で入力してください。",
        "An entry ID must be 1 to 128 characters with no space at either end.");
    public static readonly Text DuplicateEntryId = new("仕訳IDが重複しています。", "The entry ID is used more than once.");
    public static readonly Text InvalidEntryShape = new(
        "摘要は500文字以内、明細は1〜20行で入力してください。",
        "The memo can have at most 500 characters, and an entry 1 to 20 lines.");
    public static readonly Text InvalidAccount = new(
        "このレッスンの勘定科目を選んでください。", "Choose one of this lesson's accounts.");
    public static readonly Text InvalidAmount = new(
        "金額は1円以上の整数を18桁以内で入力してください。",
        "Enter the amount as a whole number of at least 1 yen, with at most 18 digits.");
    public static readonly Text InvalidActivity = new(
        "現金・現金同等物の明細にだけキャッシュフロー区分を指定してください。",
        "Set a cash flow activity on cash and cash equivalent lines only.");
    public static readonly Text InvalidPeriodOpening = new(
        "繰越できる科目の残高を1科目に1行ずつ入力してください。",
        "Enter balances only for accounts that are carried forward, one line per account.");
    public static readonly Text UnbalancedOpening = new(
        "期首残高の借方と貸方の合計が一致していません。",
        "The debit and credit totals of the opening balances do not match.");
    public static readonly Text UnbalancedEntry = new(
        "仕訳の借方と貸方の合計が一致していません。", "The debit and credit totals of the entry do not match.");
    public static readonly Text UnbalancedCashTransfer = new(
        "資金振替に指定した明細の借方と貸方の合計を一致させてください。",
        "Make the debit and credit totals of the cash transfer lines match.");
    public static readonly Text InvalidClosingAccount = new(
        "純損益の振替先に純資産の勘定科目を指定してください。",
        "Choose an equity account to transfer the net income or loss to.");

    // Allowance
    public static readonly Text UnsupportedAllowance = new(
        "この例題に貸倒引当金の調整方法はありません。", "This example has no allowance adjustment.");
    public static readonly Text InvalidAllowanceRate = new(
        "見積率は0〜100％の数値で入力してください。", "Enter the estimated rate as a number from 0 to 100%.");
    public static readonly Text InvalidAllowanceBalance = new(
        "売掛金の借方残高と貸倒引当金の貸方残高を確認してください。",
        "Check the debit balance of accounts receivable and the credit balance of the allowance for doubtful accounts.");
    public static readonly Text AllowanceLimit = new(
        "調整仕訳は18桁以内で、全体で100仕訳まで入力できます。",
        "The adjusting entry's amount can have at most 18 digits, and the journal at most 100 entries.");

    // Questions, the break-even chart, rates and settings
    public static readonly Text UnknownWorksheet = new(
        "この確認問題は見つかりません。", "These review questions were not found.");
    public static readonly Text MissingAnswers = new("少なくとも1問に回答してください。", "Answer at least one question.");
    public static readonly Text InvalidAnswers = new(
        "設問と回答の入力を確認してください。", "Check the submitted questions and answers.");
    public static readonly Text UnknownBreakEven = new(
        "この例題に損益分岐図はありません。", "This example has no break-even chart.");
    public static readonly Text UnknownRateExercise = new("この練習問題は見つかりません。", "This exercise was not found.");
    public static readonly Text InvalidRateAnswer = new(
        "回答は小数点以下 18 桁以内の数値で入力してください。",
        "Enter the answer as a number with at most 18 decimal places.");
    public static readonly Text RateAmountCount = new("金額は 1 件から 20 件まで入力してください。", "Enter 1 to 20 amounts.");
    public static readonly Text InvalidPercentage = new(
        "料率は小数点以下 18 桁以内の数値で入力してください。",
        "Enter the rate as a number with at most 18 decimal places.");
    public static Text InvalidRateAmount(int position) => new(
        $"{position} 件目の金額を小数点以下 18 桁以内の数値で入力してください。",
        $"Enter amount {position} as a number with at most 18 decimal places.");
    public static readonly Text SettingsChanged = new(
        "丸め設定が変更されました。最新の設定で解き直してください。",
        "The rounding settings have changed. Solve the exercise again with the current settings.");
    public static readonly Text SettingsLocalOnly = new(
        "丸め設定はこのコンピューターからのみ変更できます。",
        "The rounding settings can be changed only from this computer.");
    public static readonly Text InvalidRoundingSettings = new(
        "丸め方式、計算単位、小数点以下の桁数（0〜18）を確認してください。",
        "Check the rounding mode, the rounding basis and the decimal places (0 to 18).");
    public static readonly Text SettingsUnavailable = new(
        "丸め設定を保存できませんでした。時間をおいてもう一度お試しください。",
        "The rounding settings could not be saved. Try again later.");
}

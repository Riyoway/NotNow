<p align="center">
  <img src="assets/notnow.gif" width="144" height="144" alt="NotNow — 白い手のひらの一時停止マークがまばたきするアイコン">
</p>

<h1 align="center">NotNow</h1>

<p align="center"><a href="README.md">English</a> · <strong>日本語</strong> · <a href="README.ko.md">한국어</a> · <a href="README.zh-CN.md">简体中文</a></p>

<p align="center"><strong>AIに作業は続けてほしい。でも、今はそっとしておいてほしい。</strong></p>

NotNowは、ローカルで動くCLI、ツール実行前のフック、英語の[Agent Skill](skills/notnow/SKILL.md)を組み合わせたツールです。ブラウザを画面に開く操作、キー入力、デスクトップの撮影、負荷の高いビルドを保留しながら、コードの編集や軽いテストを続けられます。

たとえばフルスクリーンでゲームをしている間、対応するフックは画面を開くPlaywrightテストを止め、保留リストに記録します。代わりに画面を表示しないヘッドレス実行を提案します。ゲームを終了してもテストは自動で始まりません。再開するかどうかは自分で決められます。

**Windows・WSL対応** · [MITライセンス](LICENSE) · 実行時のnpm依存なし · テレメトリー・常駐サービスなし

## Windowsで始める

64ビット版Windows 10または11、.NET Framework 4.8、Windows Runtimeメタデータ、Node.js 20.10以上が必要です。Node.js 22で動作を確認しています。コンパイラは対応するWindowsに付属しています。まずは信頼できるソースから取得し、グローバルインストールせずにCLIを確認できます。

```powershell
git clone https://github.com/Riyoway/NotNow.git
cd NotNow
node .\bin\notnow.js help
node .\bin\notnow.js doctor
```

`notnow` をPATHから呼び出せるようにするには、npmのグローバルインストール先に書き込める状態で、同じディレクトリから次を実行します。npmには未公開のローカルパッケージです。フックが参照している間は、このフォルダを移動・削除しないでください。

```powershell
npm install --global .
notnow setup
notnow install --agents "codex,claude"
notnow doctor
```

* `setup` はWindows用の検出プログラムをローカルでコンパイルし、設定ファイルがなければ作成します。Windowsでは `install` も未作成の検出プログラムを用意します。エージェントとの連携に管理者権限は不要です。
* `--agents` を省くと、検出したすべてのクライアントが対象になります。事前に `doctor` で確認してください。プロファイルのフォルダとPATH上のコマンド名で判定するため、削除済みのアプリが検出される場合があります。
* クライアントを再起動します。Codexでは `/hooks` で2つのコマンドを確認し、信頼できる場合に承認します。Claude Codeでもフックを確認し、必要な設定を承認してください。設定ファイルがあっても、クライアントの対応状況や権限によってはフックが動きません。
* 動作確認には `notnow dnd on --for 5m` を使い、エージェントに `echo notnow-test --headed` だけを実行するよう頼みます。文字を出力するだけですが、フラグが画面表示の判定に反応します。`notnow pending` でIDを確認し、`notnow cancel ID`、`notnow dnd off` の順に実行します。確認のために実際の画面操作をさせる必要はありません。
* グローバルインストールしない場合は `notnow` を `node <absolute-path-to-bin/notnow.js>` に置き換えます。SkillはPATH上に実行ファイルがあることを想定しています。出所を確認できない同名のnpmパッケージは使用しないでください。

### 対応クライアント

| クライアント | 実行前の制御 | 会話での再確認 |
| --- | --- | --- |
| Codex CLI、Claude Code | PreToolUseで拒否。実際のCLIと模擬モデル応答で確認済み | UserPromptSubmitで情報を追加 |
| Gemini CLI | BeforeToolで拒否。通信仕様に基づくテスト済み | BeforeAgentで情報を追加 |
| Cursor バージョン1のフック | preToolUseで拒否。通信仕様に基づくテスト済み | 手動 |
| GitHub Copilot CLI | preToolUseで拒否。通信仕様に基づくテスト済み | 手動 |
| OpenCode、Cline、Windsurf、旧Roo Codeなど | Skillによる指示のみ。強制力なし | 手動 |

フックを実行しないクライアント、各種エディタ拡張、同じ提供元のデスクトップアプリでの動作は保証されません。設定場所、代替手順、WSLの設定は[連携ガイド（英語）](docs/integrations.md)を参照してください。

### Skillだけを導入する

```sh
npx skills add Riyoway/NotNow --skill notnow
```

導入されるのは指示書だけです。CLI、検出プログラム、フックは別途必要です。オフラインでは `skills/notnow` を対応するSkillフォルダにコピーします。CLIがあれば `notnow install --agents universal` でも共通のSkillだけを導入できます。

## ゲーム中や全画面表示中だけ保護する

更新後はWindows側で `notnow setup` を実行し、検出プログラムを作り直してください。`notnow games` でSteam・Epicのインストール先の件数を確認できます。タイトル名は表示しません。次のどれかを選び、`notnow status` で状態を確認します。

| コマンド | 自動保護が始まる条件 |
| --- | --- |
| `notnow mode game` | 認識したゲームが最前面にある。ウィンドウ表示も対象 |
| `notnow mode fullscreen` | 最前面のアプリがモニター全体を覆っている。ボーダーレスも対象 |
| `notnow mode game-or-fullscreen` | 上のどちらかに該当する |
| `notnow mode game-pointer` | 認識したゲームが最前面にあり、かつマウスポインターがそのウィンドウ上にある |
| `notnow mode all` | 動画や通話、直近の入力なども含む既定の判定に戻す |

設定は保存されます。手動保護、検出不能時の保護、既定の30秒間の解除猶予は引き続き有効です。ゲーム以外のソフトが含まれる場合もあります。未検出のゲームは設定の `games` に実行ファイル名を追加できます。手動登録だけで照合する場合は `autoGames` を false にします。

## よく使うコマンド

端末では要点だけを表示します。詳細は `notnow doctor --json` で確認できます。パイプやリダイレクトでは既定でJSONを出力します。要約を使う場合は `--text` を付けてください。フックは常にJSONを返します。 色を使わない場合は `--no-color` または環境変数 `NO_COLOR=1` を指定してください。

| コマンド | 動作 |
| --- | --- |
| `notnow status` | 現在の保護理由、取得できない情報、CPU・GPU負荷、アイドル状態、保護の解除待ちを表示 |
| `notnow check browser --json` | 保留リストに追加せず、実行可否と代替案をJSONで取得 |
| `notnow dnd on --reason streaming --for 2h` | 配信中として2時間保護。時間を省略すると手動で解除するまで継続 |
| `notnow dnd off` | 手動の保護を解除。自動検出は継続 |
| `notnow disable` / `notnow enable` | 実行前の制御を無効化・有効化。無効中は保留中のフックによる制限も解除 |
| `notnow pending` / `notnow pending --all` | 未完了の操作を表示。`--all` で終了済みも表示 |
| `notnow config` | 設定ファイルの場所と有効な設定を表示 |
| `notnow doctor` | クライアント検出、フック登録、検出プログラム、エラーを確認 |
| `notnow uninstall` | 現在のプロファイルから管理対象の連携を削除。ユーザーの変更、共有状態、設定は保持 |

手動保護の理由には `manual`、`game`、`meeting`、`video`、`sharing`、`streaming` を指定できます。時間の単位は `s`、`m`、`h`、`d` です。判定が `defer` でもチェック自体が成功すれば終了コードは0です。JSONの `decision` を確認してください。CLIエラー時は0以外を返します。

## 保留した操作を再開する

`ID` は `pending` に表示された識別子に置き換え、次のいずれかを選びます。

| 選択肢 | コマンド | 動作 |
| --- | --- | --- |
| 今すぐ | `notnow resume ID --now` | 保護を明示的に上書きし、60秒以内に一致する再試行を1回だけ許可 |
| 保護解除後 | `notnow resume ID --after` または `notnow resume ID` | 既定では解除の検出を最長24時間待ち、検出後30分間は一致する再試行を許可 |
| 後で | `notnow resume ID --in 30m` | 30分後から30分間許可。操作前のアクティビティ確認は継続 |
| 期限なしで保留 | `notnow hold ID` | リマインダーを停止。`notnow remind ID` で再確認の対象に戻す |
| スキップ・取消 | `notnow skip ID` または `notnow cancel ID` | 項目を終了し、同じタスクで一致する再試行を抑止 |

フックが記録した操作は、元のエージェント、セッション、ディレクトリに戻ってください。目的、現在の権限、タスクの状況を確認し、同じ内容で改めて実行を依頼します。引数やセッションが変わると承認は引き継がれません。`issued` はNotNowが許可した段階で、クライアント側が拒否する場合もあります。成功したら `notnow done ID`、失敗したら `hold` で保留し、再承認の前に内容を見直してください。

Skillだけで連携する場合は、プロジェクトのディレクトリで**機密情報を含まない短い目的**を記録します。再確認時も同じエージェント名とタスク名を使います。以下は保留、後日のユーザー承認、実行直前の確認と、段階ごとに実行する例です。

```sh
notnow defer browser --agent opencode --task checkout --intent "Review interactive checkout"
notnow pending
notnow resume ID --after
notnow claim ID --agent opencode --task checkout
```

`allow` を確認してから操作を実行し、成功後に完了として記録します。先に済ませる作業があれば、保留時に `--depends ID,ID` を付けます。手動の確認ではクライアントのフックを上書きできません。フックがすでに記録していれば、その項目を使ってください。

**承認しても自動実行されません。** NotNowは実行可能なジョブを保存せず、エージェントの起動、ポップアップ表示、過去のコマンドの再実行も行いません。対応環境では次回以降の会話で再確認を促します。非対応の場合は、次の会話で保留リストの確認を依頼してください。承認はエージェントの協力とローカルユーザーの権限に依存し、独立した本人認証機能はありません。

## 検出と制御の限界

必要なときだけ状態を確認するため、確認の合間のウィンドウ切り替えを見逃す場合があります。音楽もメディア再生に、録音もマイク使用に含まれます。全画面表示がゲームとは限りません。ミュート中の通話、画面共有、配信を検出できない場合もあります。大切な場面では手動保護を使ってください。Windowsの「応答不可」とは独立しています。

判定には一般的なツール名とシェルコマンドのパターンを使います。スクリプト内部の処理、入れ子の自動化、間接的な起動、実行中の処理、クライアント自身の画面変更は対象外になる場合があります。ヘッドレス実行の既定値はプロジェクト側で変更できるため、実際のテスト設定も確認してください。フックで任意のアプリを制御したり、実行中の処理の負荷を下げたりはできません。

## 関連資料（英語）

* [設計・プライバシー・設定](docs/architecture.md)
* [エージェントの導入・相互運用・削除](docs/integrations.md)
* [動作検証と処理時間の実測値](docs/testing.md)
* [MITライセンス](LICENSE)

**作業はそのまま、割り込みはお休み。**

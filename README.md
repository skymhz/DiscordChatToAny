# DiscordChatToAny

Discord サーバーのテキストチャンネル（およびスレッド）に投稿されたメッセージを受信し、棒読みちゃんへ読み上げ送信を行う Windows 常駐アプリケーションです。

> **制作について**: 本プロジェクトのコードおよびドキュメントは AI を活用して作成しています。

---

## 読み上げ先（TTS連携）について

* 現在は `ITtsClient` インターフェースのもと、棒読みちゃん連携（`BouyomiClient` / TCP Socket、デフォルト `127.0.0.1:50001`）に対応しています。
* 棒読みちゃん以外の読み上げエンジンや出力先への連携は、**気が向いたら** 順次実装していく予定です。

---

## 必要環境

* **OS**: Windows（`net10.0-windows`）
* **SDK / ランタイム**: .NET 10 SDK
* **読み上げソフト**: 棒読みちゃん（TCP 連携が有効になっていること）
* **Discord Bot**: Bot トークンおよび **Message Content Intent** の有効化

---

## Discord Bot の準備

1. [Discord Developer Portal](https://discord.com/developers/applications) でアプリケーションと Bot を作成します。
2. **Bot** ＞ **Privileged Gateway Intents** で **MESSAGE CONTENT INTENT** を **ON** にし、**Save Changes** を押します。
3. **OAuth2** ＞ **OAuth2 URLジェネレーター** で `bot` にチェックを入れ、**Botの権限**で（`View Channels(チャンネルを表示)`、`Read Message History(メッセージ履歴を読む)` など）をチェックし、生成されたURLを開きDiscordサーバーに参加させる。

---

## ビルドと起動方法

### ビルド

PowerShell でプロジェクトディレクトリに移動し、`dotnet build` を実行します。

```powershell
cd C:\Dev\DiscordChatToAny\DiscordChatToAny
dotnet build
```

出力先（Debug）：
`C:\Dev\DiscordChatToAny\DiscordChatToAny\bin\Debug\net10.0-windows\DiscordChatToAny.exe`

Release ビルドを行う場合：

```powershell
cd C:\Dev\DiscordChatToAny\DiscordChatToAny
dotnet build -c Release
```
出力先(単体実行ファイル)：
`C:\Dev\DiscordChatToAny\DiscordChatToAny\bin\Debug\net10.0-windows\DiscordChatToAny.exe`


単体実行ファイル（自己完結型・1ファイル）として出力する場合：

```powershell
cd C:\Dev\DiscordChatToAny\DiscordChatToAny
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

出力先(単体実行ファイル)：
`C:\Dev\DiscordChatToAny\DiscordChatToAny\bin\Release\net10.0-windows\win-x64\publish`


---

## 主な機能

* **接続・チャンネル管理**: Bot トークンの保存、起動時自動接続、サーバー／チャンネルツリーでの読み上げ対象選択、スレッド読み上げの有無設定。
* **読み上げルール**: Bot 発言の無視、投稿者名の読み上げ設定（毎回／連続時省略／読まない）、最大文字数制限と超過時末尾、URL・カスタム絵文字・添付ファイルの置換。
* **キュー・スキップ制御**: キュー滞留時のスキップ閾値設定と超過時挙動、スキップ件数通知。
* **ログ・トレイ常駐**: タスクトレイへの格納／常駐、Discord 読み込みログ（`DC_*`）と棒読みちゃん送信ログ（`BY_*`）の分離表示、ログ保存・消去。

---

## 運用上のメモ・既知の挙動

* Discord Gateway 側の事情で一時的な切断・再接続が発生することがあります。
* 切断イベント後にセッションが再開された際、画面上の接続状態表示と実際の通信状態の反映タイミングにズレが出ることがあります。
* Bot トークンなどの設定値はユーザー環境内に保存されるため、リポジトリへ機密情報や個人設定ファイルをコミットしないようご注意ください。

### 注意点

* `--self-contained true -p:PublishSingleFile=true` は .NET ランタイムを含めるため、通常の `dotnet build` より出力サイズが大きくなり、ビルド時間も長くなります。
* 自分用 PC で使う分には `dotnet build` で十分なので、「別の環境へ単体で持ち運ぶ場合」という位置づけで書いておくと分かりやすいです。

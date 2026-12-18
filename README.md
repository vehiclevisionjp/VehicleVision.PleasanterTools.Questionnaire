# VehicleVision.PleasanterTools.Questionnaire

**Pleasanter をバックエンドにした Web アンケート・Web フォームアプリ。**

- 回答画面は **Google Forms / Microsoft Forms に近い見た目・操作感**
- **アンケートの定義（設問・選択肢・分岐・テーマなど）は本アプリの管理画面で作り、本アプリの DB に持つ。**
  Pleasanter のサイトの列へは、設問ごとのマッピングで回答をコピーする
  （[`_documents/アーキテクチャ方針.md`](_documents/アーキテクチャ方針.md) 7・8 章）
- **回答データは Pleasanter のレコードとして蓄積する**
- **Pleasanter 本体は改造しない。** 標準 Web API を利用する独立したアプリ

主な機能は [`_documents/機能一覧.md`](_documents/機能一覧.md)、作り方は
[`_documents/アンケート作成-運用手順書.md`](_documents/アンケート作成-運用手順書.md) を参照。

## マニュアル

導入・設定・使い方・バージョンごとの対応は、
[Questionnaire の公開マニュアル](https://pleasanter.docs.vehiclevision.jp/tools/questionnaire-overview)をご覧ください。

## 構成

```mermaid
flowchart LR
    U["回答者<br/>ブラウザ"]
    subgraph APP["本アプリ（ASP.NET Core / net10.0）"]
        SPA["回答画面<br/>TypeScript + Svelte"]
        BFF["BFF"]
        QDB[("本アプリの DB<br/>アンケート定義・送信待ち")]
    end
    PL["Pleasanter<br/>標準 API"]

    U --> SPA --> BFF
    BFF --> QDB
    BFF -->|"回答を列へコピーして保存<br/>GetSite で列を調べる<br/>（APIキーはサーバ側のみ）"| PL
```

**API キーはサーバ側だけが持つ。** Pleasanter の API キーはリクエストボディに載せる方式のため、
ブラウザから直接 Pleasanter を叩く構成は取れない。

詳細は [`_documents/アーキテクチャ方針.md`](_documents/アーキテクチャ方針.md)。

## 技術スタック

Pleasanter 本体（`Pleasanter_1.5.9.1`）に揃えている。

| 層 | 採用 |
| --- | --- |
| ランタイム | .NET 10（`net10.0`）／SDK `10.0.100` |
| サーバ | C# / ASP.NET Core |
| フロントエンド | TypeScript + Vite + Svelte + SCSS |
| Pleasanter との接続 | 標準 Web API |

## ご利用上の注意

### 日本郵便の郵便番号・デジタルアドレス API を使うとき

ルックアップ項目の参照元として、日本郵便の郵便番号・デジタルアドレス API を使う機能は、**準備中（未実装）** です。
使えるようになった後の注意として、先に書いておきます。

- **SaaS 型（API の認証キーを提供者が預かり、複数の顧客に使わせる形）では使用できません。**
  日本郵便の利用規約は、API の第三者企業への提供を禁じています
  （提供が要る場合は、システム登録時に「API 組込みシステムの第三者提供特約」への同意が要ります）。
- 本アプリは、日本郵便の認証キーを預かりません。**本アプリを使う方が、自分で日本郵便の API を申し込み、
  自分の認証キーを管理画面へ登録して使う**形です。
- 利用の形が、日本郵便の利用規約・特約に合うかは、**利用者ご自身で、日本郵便の利用規約を読んで判断してください。**
  本アプリの提供者は、規約への適合を保証しません。

出典: 日本郵便の API のサービスご利用上の注意事項（参照日 2026-11-06）。
詳細は [`_documents/日本郵便参照元の確認-運用手順書.md`](_documents/日本郵便参照元の確認-運用手順書.md)。

## 貢献する

**貢献の前に [`CLA.md`](CLA.md) への署名が要ります**（デュアルライセンスのため）。
手順は [`CONTRIBUTING.md`](CONTRIBUTING.md) を見てください。

## 導入する

GitHub Release には、Azure App Service（Windows Web App を基本とし、Linux Web App でも動作する）と
オンプレミス IIS で共用できる配置用 ZIP と SHA-256 を添付する。**Pleasanter の DB とは別に本アプリ専用 DB を作る。**
マイグレーションは起動時に自動で当たる（v0.5.0 から既定。無効にして手で当てることもできる）。

初回導入、設定、DB作成、更新、ロールバックは
[`_documents/導入-更新運用手順書.md`](_documents/導入-更新運用手順書.md)を参照する。

- Pleasanter と同じホスト名のサブパス（例 `/questionnaire/`）に置く:
  [`_documents/サブパス配置-運用手順書.md`](_documents/サブパス配置-運用手順書.md)
- Pleasanter のログインで管理画面へ入る（シングルサインオン。v0.7.0）:
  [`_documents/Pleasanter-SSO-運用手順書.md`](_documents/Pleasanter-SSO-運用手順書.md)
- 設定の一覧: [`_documents/設定パラメータ一覧.md`](_documents/設定パラメータ一覧.md)

### Pleasanter の API キーとログイン条件

- **アンケートのデータ連携**。ルックアップや回答の代理投稿には、サーバ側で設定した API キーを使います。
  キーの持ち主には、対象サイトの読み取り（Read）や作成など、連携で行う操作に必要な権限を付けます。
- **管理画面の Pleasanter ログイン**。SessionLink が利用者本人の Cookie で `POST /api/users/get` を呼び、本人情報を読み取ります。
  利用者本人の API キーの発行は不要です。Pleasanter ですでに API を使える利用者に、個別の「API の利用を許可」を追加する必要もありません。
  利用者の API 呼び出しが禁止されていると、読み取りでも `403` になり、この方式ではログインできません。

## 破壊的変更（0.13.x から更新する場合）

- 検証用の環境変数 `PLEASANTER_ALLOW_INSECURE_HTTP` を `VVPT_PLEASANTER_ALLOW_INSECURE_HTTP` へ改名した。
  **旧名は検出も受け付けもしない**（旧名だけの環境では新名が未設定として扱われる）。設定している環境は書き換える
  （本番では有効にしない設定）。試験環境のスクリプトの `PLEASANTER_BASE_URL`・`PLEASANTER_API_KEY` も
  `VVPT_PLEASANTER_BASE_URL`・`VVPT_PLEASANTER_API_KEY` へ改名した
- `--migrate` / `--migrate-status`: DB の待機期限切れの終了コードが 2 から 1 になり、出力に `[OK]`・`[ERROR]` の接頭辞が付き、
  進行表示は標準エラーへ移った。`--wait-for-db` は `N`・`=N`・`:N` の 3 書式を受ける

対応表・直し方・影響は [`_documents/導入-更新運用手順書.md`](_documents/導入-更新運用手順書.md) の
「3.4 破壊的変更（旧版から更新する場合）」を参照。

## 開発をはじめる

**VS Code を使うなら [`_documents/開発環境.md`](_documents/開発環境.md) を見ること。**
ビルド・テスト・デバッグ・検証環境の起動を `.vscode` のタスクと構成にまとめてある
（環境変数を手で並べなくてよい）。

```bash
git clone https://github.com/vehiclevisionjp/VehicleVision.PleasanterTools.Questionnaire.git
cd VehicleVision.PleasanterTools.Questionnaire
```

Pleasanter 本体の参照ソースは開発・CI に不要です。
仕様を調べる場合だけ、[参照ソースの取得手順](_reference/README.md)に従って取得します。

### 開発環境は Docker で完結する

**ホストに .NET SDK も node も DB クライアントも要らない。**
Pleasanter・3 種類の RDBMS・本アプリをまとめて起動する。

```bash
docker compose --profile sqlserver up -d --wait   # SQL Server で動かす
docker compose --profile postgres  up -d --wait   # PostgreSQL で動かす
docker compose --profile mysql     up -d --wait   # MySQL で動かす
docker compose --profile "*" down -v              # 後片付け
```

| 到達先 | URL |
| --- | --- |
| 本アプリ | <http://localhost:8081> |
| Pleasanter | <http://localhost:8080>（`Administrator` / `pleasanter`） |

- **Pleasanter は profile を持たないので常に起動する**
- **[`tools/pleasanter-testenv/`](tools/pleasanter-testenv/README.md) を同時に起動しないこと。**
  ポートが衝突する。あちらは Pleasanter 単体の検証専用
- **Windows の Git Bash からは `MSYS_NO_PATHCONV=1` を付ける**

### ホストで直接ビルドする場合

.NET 10 SDK が要る（`global.json` で固定）。フロントエンドを直接ビルドするなら Node も要る。

```bash
cd src/VehicleVision.PleasanterTools.Questionnaire.Frontend
npm ci && npm run build   # 成果物は .Web/wwwroot へ出る
```

```bash
dotnet build
dotnet test
./scripts/license-check.sh
```

#### 動作確認（起動しているアプリへ HTTP で当てる）

```bash
docker compose --profile sqlserver up -d --wait
./scripts/smoke.sh
```

**単体テストでは見えない部分**（静的ファイルの配信・SPA のフォールバック・
セキュリティヘッダ・存在しない公開 ID の扱い）を見る。

#### 結合テスト（実機の Pleasanter に当てる）

**環境変数を設定したときだけ実行される。**

```bash
docker compose --profile postgres up -d --wait
QUESTIONNAIRE_INTEGRATION=1 dotnet test tests/VehicleVision.PleasanterTools.Questionnaire.Integration.Tests
```

> **設定していないと、結合テストは何も検証せずに緑になる。**
> **その緑を「通った」と読まないこと。** CI では必ず設定する。

### 設定

設定は `App_Data/Parameters/*.json` に置く（Pleasanter 本体と同じ方式）。
**API キーの実値はコミットしない。** 詳細は
[`App_Data/Parameters/README.md`](App_Data/Parameters/README.md)。

## リポジトリ構成

| パス | 内容 |
| --- | --- |
| [`_documents/アーキテクチャ方針.md`](_documents/アーキテクチャ方針.md) | 構成方針・決定事項・未確定事項 |
| [`_documents/機能一覧.md`](_documents/機能一覧.md) | Forms 相当のどこまで作るか |
| [`_documents/実機検証結果.md`](_documents/実機検証結果.md) | 実機で確定した Pleasanter の挙動 |
| [`_documents/データモデル設計.md`](_documents/データモデル設計.md) | DB スキーマ・版管理・3 RDBMS の型対応 |
| [`_documents/アプリケーション設計.md`](_documents/アプリケーション設計.md) | プロジェクト構成・API・送信ワーカー |
| [`_documents/画面設計.md`](_documents/画面設計.md) | 回答画面・管理アプリ |
| [`_documents/アンケート公開状態-フロー.md`](_documents/アンケート公開状態-フロー.md) | 公開状態の遷移と、編集が効く先 |
| [`_documents/非機能設計.md`](_documents/非機能設計.md) | セキュリティ・障害時・テスト・運用 |
| [`_documents/多言語対応方針.md`](_documents/多言語対応方針.md) | 画面の言語（7 言語）と文言の持ち方 |
| [`_documents/開発環境.md`](_documents/開発環境.md) | Docker の検証環境・VS Code・結合テスト |
| [`_documents/ブランチ運用方針.md`](_documents/ブランチ運用方針.md) | ブランチ・保護ルール |
| [`_documents/リリース手順書.md`](_documents/リリース手順書.md) | バージョンの付け方・リリース手順 |
| [`_documents/AKS-導入更新運用手順書.md`](_documents/AKS-導入更新運用手順書.md) | AKS への導入・ACR 発行・更新・ロールバック |
| [`_documents/導入-更新運用手順書.md`](_documents/導入-更新運用手順書.md) | Azure Web App／オンプレミス IIS への導入・DB作成・更新 |
| [`_documents/サブパス配置-運用手順書.md`](_documents/サブパス配置-運用手順書.md) | Pleasanter と同じホスト名のサブパスへの配置（IIS・Apache・Nginx・Azure） |
| [`_documents/Pleasanter-SSO-運用手順書.md`](_documents/Pleasanter-SSO-運用手順書.md) | Pleasanter のログインで管理画面へ入る（シングルサインオン） |
| [`_documents/SAML認証-運用手順書.md`](_documents/SAML認証-運用手順書.md) | SAML 2.0 でのログイン |
| [`_documents/設定パラメータ一覧.md`](_documents/設定パラメータ一覧.md) | `QUESTIONNAIRE_*` 設定の一覧 |
| [`_documents/アンケート作成-運用手順書.md`](_documents/アンケート作成-運用手順書.md) | アンケートの作成から公開まで |
| [`_documents/添付ファイル検査-運用手順書.md`](_documents/添付ファイル検査-運用手順書.md) | ウイルススキャンの構成と運用 |
| [`_documents/管理者の棚卸し-運用手順書.md`](_documents/管理者の棚卸し-運用手順書.md) | 管理者アカウントの定期見直し |
| [`_documents/管理APIのトークン-運用手順書.md`](_documents/管理APIのトークン-運用手順書.md) | 管理 API のトークン（API キー）の有効化・発行・失効・棚卸し・漏えい時の手順 |
| [`_documents/管理APIのトークン認証-方針案.md`](_documents/管理APIのトークン認証-方針案.md) | 管理 API をトークン認証で使う設計案（Issue #1012） |
| [`tools/pleasanter-testenv/`](tools/pleasanter-testenv/README.md) | 検証環境（Docker） |
| `_reference/Implem.Pleasanter` | Pleasanter 本体（**AGPL v3 / 参照専用**）。[README](_reference/README.md) |
| `App_Data/Parameters/` | 設定ファイル |
| `scripts/` | 開発補助スクリプト |

## 開発規約

**[`.github/copilot-instructions.md`](.github/copilot-instructions.md) が単一の参照元。**
Claude Code は [`CLAUDE.md`](CLAUDE.md)、その他のエージェントは [`AGENTS.md`](AGENTS.md) から辿る。

- **Pleasanter 本体（AGPL v3）のコードは取り込まない。** `_reference/` は事実確認の参照専用
- Issue・PR・コミットメッセージはすべて日本語
- 作業ブランチは `develop` から分岐させる

## ライセンス

**デュアルライセンス**で提供します。詳細は [`LICENSING.md`](LICENSING.md)。

| | ライセンス | 想定する利用 |
| --- | --- | --- |
| A | [GNU AGPL v3 以降](LICENSE) | オープンソースとして利用・改変・再配布する場合 |
| B | [株式会社ピー・エム・シー ITソリューション事業部の商用ライセンス](LICENSE-COMMERCIAL.md) | AGPL の義務を負わずに利用したい場合（個別契約） |

SPDX 表記: `AGPL-3.0-or-later OR LicenseRef-PMC-Commercial`

**Pleasanter 本体（AGPL v3）を取り込まないことが、デュアルライセンスの前提です。**
取り込むと商用ライセンスでの提供ができなくなります。依存 OSS も寛容ライセンス
（MIT / BSD 系 / Apache-2.0）に限定します（[`NOTICE`](NOTICE)）。

Copyright (C) PMC Co., Ltd. IT Solution Div.

# Pleasanter SSO 運用手順書

**Pleasanter にログインしている人が、そのまま本アプリの管理画面へ入れるようにする**（シングルサインオン）
手順と、その仕組み・前提・配置例（Issue #464）。

**既定は無効。** 設定しなければ、これまでどおりログイン ID とパスワード（＋ 2 要素）、または SAML だけになる。

- 実装: `src/VehicleVision.PleasanterTools.Questionnaire.Web/Services/PleasanterSsoSettings.cs`、
  `Services/PleasanterSsoOptionsProvider.cs`、`Services/PleasanterSsoVerifier.cs`、
  `Services/PleasanterSsoAuthenticator.cs`、`Services/PleasanterSsoSessionRevalidator.cs`、
  `Endpoints/AdminPleasanterSsoEndpoints.cs`
- 本人確認の問い合わせと設定の読み取り・検証: SessionLink（NuGet `VehicleVision.PleasanterTools.SessionLink` 0.7.0）の
  `PleasanterSsoClient`・`PleasanterSsoAdminSettings`・`PleasanterSsoOptions`。
  当初は本アプリの実装を Core.Web へ移していた（Issue #706）が、Pleasanter のログインは SessionLink へ集約した（Issue #1171）。
  本アプリは鍵の接頭辞・ログのカテゴリ・Cookie の接頭辞を渡す
- 保存先: `src/VehicleVision.PleasanterTools.Questionnaire.Data/PleasanterSsoSettingStore.cs`、
  `Migrations/M0032_PleasanterSsoSettings.cs`
- 画面: `src/VehicleVision.PleasanterTools.Questionnaire.Frontend/src/admin/components/SignInPanel.svelte`、
  `components/PleasanterSsoSettingsPanel.svelte`、`lib/pleasanterSso.ts`
- **追加した依存は無い**（`NOTICE` の変更なし）
- **Pleasanter 本体のコードは参照も取り込みもしていない**（規約 6）
- **Pleasanter 側に何も置かない。** 本人は Pleasanter の標準の API で確かめるので、定義ファイルも
  Pleasanter の再起動も要らず、DBMS ごとの SQL も要らない

> ⚠️ **本アプリと Pleasanter を同じホスト名で動かすことが前提**（[4 章](#4-前提)）。
> 本番では**本アプリをサブパス（例 `/questionnaire/`）に置く**（`QUESTIONNAIRE_PATH_BASE`。[サブパス配置-運用手順書](サブパス配置-運用手順書.md)）。
> 手元の検証（`localhost` のポート違い）ではサブパスにしなくても動く。

## 1. できること

| 項目 | 内容 |
| --- | --- |
| 起点 | 本アプリのログイン画面の「Pleasanter でログイン」ボタン。**ログイン画面を開いた時点で一度だけ黙って確かめ、既に Pleasanter にログインしていればそのまま入る** |
| Pleasanter 未ログインのとき | Pleasanter のログイン画面を別窓で開き、2 秒ごとに確かめる。ログインが済むと自動で入る（最長 5 分） |
| 利用者の突き合わせ | **ログイン ID**（Pleasanter の `LoginId` を本アプリのログイン ID として扱う。SAML と同じ） |
| 本人の確かめ方 | **標準の API**: `/api/users/get` を 1 回、読むだけ。**利用者の API 利用が禁止されている（403）と入れない**（[2.3](#23-利用者の-api-利用を禁止しているとき)） |
| 未登録の利用者 | **拒絶**（既定）か **その場で登録**（JIT）を選べる。JIT の役割も選べる。許可する組織・グループが空の場合は自動登録しない |
| Pleasanter 側の 2 要素 | **終えた人しか通らない**（TOTP・メールのワンタイムパスワードとも実機で確認。[6 章](#6-2-要素認証の扱い)） |
| 本アプリの 2 要素 | **SAML と同じ扱い**（登録済みなら通す、`required` なら登録させる） |
| 再検証 | 既定 5 分ごとに Pleasanter に確かめ直す。Pleasanter でログアウト・無効化された人、許可した所属を外れた人は本アプリからも落とす |
| ログアウト | 本アプリから落とす。設定すれば続けて Pleasanter のログアウト画面へ移す |
| 設定の反映 | DB の設定は**再起動なし**で反映する（30 秒以内） |
| 設定できる人 | `Administrator` だけ（権限 `settings.pleasanterSso`） |

### SessionLink の切り替えは廃止した

本人確認は SessionLink の 1 本です（Issue #1171）。旧版の外部設定
`QUESTIONNAIRE_PLEASANTERSSO_USE_SESSIONLINK` と `QUESTIONNAIRE_PLEASANTERSSO_SESSIONLINK_TENANT_ID` は読みません
（βの間は旧設定の読み替えをしない）。テナントは、Pleasanter が返した本人の行の `TenantId` を使います。

## 2. 仕組み

Pleasanter は IdP ではない（外部アプリへトークンを発行する口もログイン API も無い）。
代わりに、**ブラウザが持つ Pleasanter の cookie を本アプリのサーバが Pleasanter へ転送し、
Pleasanter 自身に「この cookie の持ち主は誰か」を答えさせる。**

本人は Pleasanter の標準の API で確かめる。転送した cookie で次の 1 回だけを呼ぶ。**読むだけで、Pleasanter へは何も書かない。**

```text
POST {内部 URL}/api/users/get
{"ApiVersion":1.1,"View":{"ColumnFilterHash":{"UserId":"[\"Own\"]"}}}
```

Pleasanter は利用者 ID の絞り込みの `Own` を**ログイン中の利用者 ID に置き換える**ので、本人の 1 行だけが返る。
応答の `TenantId`・`UserId`・`LoginId`・`Name` をそのまま使う。
利用者の API 利用を禁止している Pleasanter で 403 が返ったときの扱いは [2.3](#23-利用者の-api-利用を禁止しているとき)。

```mermaid
sequenceDiagram
    actor 管理者
    participant B as ブラウザ
    participant Q as 本アプリ
    participant P as Pleasanter

    管理者->>B: 管理画面を開く
    B->>Q: POST /api/admin/pleasanter-sso/check（Pleasanter の cookie も同じホストなので届く）
    Q->>P: POST /api/users/get（UserId = Own。cookie だけ転送。API キーは送らない）
    alt Pleasanter にログイン済み
        P-->>Q: 200 本人 1 行（TenantId・UserId・LoginId）
        Q->>Q: LoginId で管理者を探す（居なければ拒否か JIT）
        Q-->>B: 本アプリの cookie を発行（2 要素を登録済みなら先に 2 要素）
    else 未ログイン
        P-->>Q: 401
        Q-->>B: unauthenticated
        B->>P: ログイン画面を別窓で開く（ここで 2 要素も済ませる）
        loop 2 秒ごと
            B->>Q: POST /api/admin/pleasanter-sso/check
        end
    end
    loop 既定 5 分ごと（管理 API の要求のたび）
        Q->>P: POST /api/users/get（同じく cookie だけ）
        P-->>Q: 同じ人なら続ける／401・別人・接続不可なら本アプリも落とす
    end
```

### 2.1 ソースでの根拠（`_reference/Implem.Pleasanter`、`Pleasanter_1.5.8.1` / `626a173e`）

| 事実 | 根拠 |
| --- | --- |
| API は cookie でも認証される（API キーが無ければ `User.Identity.Name` で利用者を引く） | `Implem.Pleasanter/Libraries/Requests/Context.cs:489-508` |
| `/api/users/get` は認証されていなければ 401 | `Implem.Pleasanter/Controllers/Api/UsersController.cs:21-38` |
| 利用者 ID の絞り込みの `Own` はログイン中の利用者 ID に置き換わる | `Implem.Pleasanter/Libraries/Settings/View.cs:2439-2482`（`ConvertedValue` / `ConvertedOwn`） |
| `/api/users/get` は呼んだ人のテナントの利用者だけを返す | `Implem.Pleasanter/Models/Users/UserUtilities.cs:5063-5190`（`Users_TenantId(context.TenantId)`） |
| `/api/users/get` は利用者の API 利用が禁止されていると 403 | `UserUtilities.cs:5072`（`UserValidators.OnEntry`）→ `Libraries/General/Validators.cs:72-85`、`Libraries/Settings/UserSettings.cs:102-108` |
| `/api/sessions/set` は認証されていなければ 401、API 利用の禁止は見ない。応答に利用者 ID が載る | `Implem.Pleasanter/Controllers/Api/SessionsController.cs:35-50`、`Models/Sessions/SessionUtilities.cs:354-390` |
| 2 要素を終えるまで認証 cookie は出ない | `Implem.Pleasanter/Models/Users/UserModel.cs:4711-4748` |
| API の Token 検査は既定で無効 | `Implem.Pleasanter/App_Data/Parameters/Security.json` の `TokenCheck: false`、`Filters/CheckApiContextAttributes.cs` |
| 認証 cookie は `Cookie.Domain` を設定していない（ホスト単位でしか届かない） | `Implem.Pleasanter/Startup.cs:150-190` |
| ログアウトは、受け取った cookie を `Pleasanter_` と `ExcludeCookiePrefixes` 以外すべて消す | `Implem.Pleasanter/Libraries/Requests/Context.cs:1365-1381`、`Libraries/Security/Authentications.cs:39-45` |

### 2.2 実機での確認（`tools/pleasanter-testenv`、Pleasanter 1.5.8.1 ＋ SQL Server 2025）

> 以下の「代わりの経路」（`sessions/set` と API キー）は、Issue #1171 で廃止した。当時の確認の記録として残す。

**`users/get` と代わりの経路（2026-09-25）:**

| 手順 | 結果 |
| --- | --- |
| 一般利用者（`sso-user1`）の cookie で `users/get`（`UserId = Own`） | 200、`TotalCount` 1、`LoginId` `sso-user1`（UserId=2） |
| `Administrator` の cookie で同じ | 200、`TotalCount` 1、`LoginId` `Administrator` |
| 偽の `Pleasanter_SessionGuid` だけ | 401 |
| 絞り込みを付けない `users/get`（一般利用者） | 見える利用者が全部返る（2 件）。本アプリは `Own` の絞り込みを必ず付ける |
| `User.json` の `DisableApi` を `true`・API キーなし | 403。本アプリは接続不可として扱い、設定を案内する警告を出す |
| `DisableApi` を `true`・本アプリに API キーあり（キーの持ち主は `AllowApi`） | `sessions/set` 200（UserId=2）→ API キーで `users/2/get` 200 → 本人 |
| 同上・API キーが違う | `users/2/get` が 401。**未ログインではなく接続不可**として扱う |
| **TOTP 有効**・パスワードだけ通した段階 | 401（`Pleasanter_SessionGuid` しか無い） |
| **TOTP 有効**・コード入力後 | 200、本人 |

いずれも当時の本アプリの検証サービス（`PleasanterSessionVerifier`）に実際の cookie を渡して確かめた
（当時は本アプリの実装。Issue #706 で Core.Web へ移し、Issue #1171 で SessionLink へ置き換えた）。

**2026-09-24 の確認（当時は本人確認に拡張 SQL を使っていた。拡張 SQL の方式はその後削除した）:**
cookie の認証（`context.Authenticated`）と本アプリ側の流れは本人確認の問い合わせに依らないため、
記録として残す。

| 手順 | 結果 |
| --- | --- |
| ログアウト後の（古い）cookie | 401 |
| **メールのワンタイムパスワード有効**・パスワードだけ | 401 |
| **メールのワンタイムパスワード有効**・コード入力後 | 200 |
| 本アプリ（SQLite で起動）の確認の入口 → 管理 API → Pleasanter でログアウト → 再検証 | 入れる → 使える → 間隔を過ぎた最初の要求で 401、セッションも消える |
| 本アプリの 2 要素を `required` にして確認の入口 | `next=enroll` → 登録 → ログイン後も Pleasanter の印が引き継がれ再検証の対象になる |

### 2.3 利用者の API 利用を禁止しているとき

`User.json` の `DisableApi` や利用者ごとの API 禁止を使っていると、利用者の cookie で呼んだ
`/api/users/get` は **403** になる（2.1 の表）。**このとき、その利用者は入れない。**

- 画面は「Pleasanter の API の利用が許可されていないため、ログインできません。Pleasanter の管理者へ API 利用の許可を依頼してください。」と案内する
  （確認の入口は 403・`code=api-unavailable`）
- 操作の記録の理由は `api-unavailable`（SessionLink の `ApiUnavailable` に対応）
- **本アプリの API キーで代わりに確かめる経路（`sessions/set` と `users/{id}/get`）は廃止した**（Issue #1171）。
  許可する組織・グループの判定も、利用者本人の cookie で所属を取る（API キーを使わない）
- 許可できない運用では、SAML など別のログイン方法を使う

**ログイン時の本人確認に利用者本人の API キーは不要。** すでに Pleasanter の API を使える利用者に、個別の「API の利用を許可」を追加する必要はない。
ルックアップや回答の代理投稿にはサーバ側で設定した API キーを使う。
（旧版では、本アプリの API キーで代わりに確かめられたため、API を禁止したまま使えた。更新前に確認する）

#### 実機確認

2026-12-18 に Pleasanter 1.5.10.0（PostgreSQL）と Questionnaire 0.23.0 を使った。両方の利用者が Pleasanter にログインできた。
本人の API キーは未発行で、個別の「API の利用を許可」は付与していない。

- 既存の設定で API を使える利用者は、管理画面へのログインに成功し、セッション確認が `authenticated: true` になった。
- 個人設定で API 利用を禁止した利用者は、Pleasanter が HTTP 403 を返した。
  Questionnaire のログイン確認も HTTP 403（`api-unavailable`）を返し、管理画面のセッションを発行しなかった。
  セッション確認は HTTP 200 で `authenticated: false` を返した。

## 3. 決めていること（変えないこと）

- ⚠️ **Pleasanter の API キーをブラウザへ渡さない**（規約 8）。**本人確認・所属の確認に API キーは使わない**（Issue #1171。cookie だけで問い合わせる）
- ⚠️ **本アプリの cookie（`q.` で始まるもの）は Pleasanter へ送らない。** 設定で `q` や `q.admin` を
  転送対象に書くことも拒否する
- ⚠️ **成功と判断するのは、JSON の業務ステータスが 200 で、TenantId・UserId（1 以上の整数）・LoginId が
  きっちり読めた 1 行だけ**（`users/get` は `TotalCount` も 1）。応答を正しく読めたことを確かめるため。
  転送（3xx）・HTML・時間切れ・JSON でないもの・5xx・0 行・複数行は
  すべて「接続不可」で、**決して成功にしない。** cookie を転送した問い合わせの 401（HTTP でも業務ステータスでも）だけが「未ログイン」
- **cookie を覚えない・転送を追わない HttpClient を使う**（`UseCookies=false`、`AllowAutoRedirect=false`）。
  cookie は要求ごとに `Cookie` ヘッダで付ける。ある管理者の cookie を別の管理者の問い合わせへ混ぜない
- **cookie の値はログへ出さない。** 転送した個数と応答の状態・時間だけを残す
- **内部 URL はサーバ間の問い合わせにだけ使う。** 画面へ返すのはログイン・ログアウト画面の URL だけ
- **最初の管理者を Pleasanter から作らせない。** 管理者が 0 人の間、確認の入口は 409 を返し、
  最初の管理者を作る画面にボタンも出さない（SAML と同じ理由。誰でも全権を取れてしまう）
- **確認の入口は JSON の本文（空の `{}`）でしか受けない。** 他所のサイトの form から勝手にログインさせない
- **確認の入口はログインの試行（5 分に 10 回）とは別の枠**（送信元 IP ごとに 5 分に 300 回）。
  ログインを待つ間の問い合わせで、合言葉のログインまで止めない
- **「まだ Pleasanter にログインしていない」だけの問い合わせは操作の記録に残さない。**
  入った・断られた・接続不可は `Core_AuditLogs` に残す（`loginId`、`pleasanterTenantId`、`pleasanterUserId`、`result`）
- **再検証で接続できなかったときにセッションを延ばさない。** 本アプリからも落とし、管理 API は 503 を返す
- **機能を無効にしたら、それで入っていた人も次の要求で落とす**（確かめる手段が無いため）

## 4. 前提

### 4.1 同じホスト名で動かすこと

cookie はホスト名単位でしか届かない。Pleasanter は `Cookie.Domain` を設定していないので、
**本アプリと Pleasanter を同じホスト名で動かす**必要がある。**ポートは cookie の区別に使われない**ので、
手元では `http://localhost:8080`（Pleasanter）と `http://localhost:5067`（本アプリ）のように並べても動く。

本番では、**Pleasanter を `/`、本アプリを `/questionnaire/` のようなサブパスに置く。**
Pleasanter の cookie は Pleasanter 自身の PathBase に閉じるため、逆（Pleasanter をサブパス）だと
本アプリへ届かない（詳細は #465）。

本アプリのサブパスは `QUESTIONNAIRE_PATH_BASE` で指定する。設定と配置の詳細は
[サブパス配置-運用手順書](サブパス配置-運用手順書.md) を参照。

### 4.2 Pleasanter の `TokenCheck` を無効のままにすること

`App_Data/Parameters/Security.json` の `TokenCheck` が `true` の Pleasanter では、API に
リクエストごとのトークンを求めるため**動かない。** 既定は `false`。

### 4.3 Pleasanter の IP 制限を使っているなら、本アプリのサーバを許可すること

問い合わせの送信元は**本アプリのサーバ**（ブラウザではない）。`Security.json` などで
Pleasanter への接続元を絞っている場合は、本アプリのサーバの IP アドレスを許可する。

### 4.4 Pleasanter のログアウトは本アプリの cookie も消すことがある

Pleasanter はログアウト時に、**受け取った cookie を `Pleasanter_` で始まるもの以外すべて消す**
（2.1 の表）。本アプリの cookie（`q.admin`）が同じパスで Pleasanter にも届く構成
（手元のポート違いなど）では、**Pleasanter でログアウトすると本アプリからも即座にログアウトされる。**
本アプリをサブパスに置いた構成では、本アプリの cookie の Path がサブパスに絞られるため届かないので消されず、
本アプリ側の再検証（既定 5 分以内）で落ちる。
消されたくない場合は Pleasanter の `Security.json` の `ExcludeCookiePrefixes` に `q.` を足す。

## 5. Pleasanter 側の準備

### 5.1 準備は要らない

**Pleasanter 側に何も置かない。** 定義ファイルも Pleasanter の再起動も要らず、DBMS の違いも関係しない。
本アプリの設定で内部 URL などを入れるだけでよい（7 章）。

置いた設定を確かめるには、Pleasanter にブラウザでログインしてから、本アプリの
**Pleasanter ログイン設定 → 接続の試験** を押す（保存前の値で問い合わせる）。
本人のログイン ID・利用者 ID・テナント ID が出れば正しい。

コマンドで確かめる場合（Pleasanter に直接）:

```bash
# ログインして cookie を得る
curl -s -o /dev/null -c jar.txt -b jar.txt http://localhost:8080/users/login
curl -s -o /dev/null -c jar.txt -b jar.txt -H "X-Requested-With: XMLHttpRequest" \
  --data-urlencode "Users_LoginId=Administrator" --data-urlencode "Users_Password=..." \
  "http://localhost:8080/users/authenticate?ReturnUrl="

# API キー無しで、本人だけに絞って users/get を呼ぶ（TotalCount が 1 で本人が返る）
curl -s -b jar.txt -H "Content-Type: application/json" \
  -d '{"ApiVersion":1.1,"View":{"ColumnFilterHash":{"UserId":"[\"Own\"]"}}}' \
  http://localhost:8080/api/users/get
```

### 5.2 利用者の API 利用を禁止している Pleasanter

`User.json` の `DisableApi` などで利用者の API 利用を禁止していると、その利用者は Pleasanter のログインで入れない（2.3）。
利用者の既定が API 利用禁止の場合は、その利用者の `AllowApi` を確認する。
すでに Pleasanter の API を使える利用者に、個別の「API の利用を許可」を追加する必要はない。

## 6. 2 要素認証の扱い

### 6.1 Pleasanter 側の 2 要素（TOTP・メールのワンタイムパスワード）

**Pleasanter は 2 要素を終えるまで認証 cookie を出さない**（2.1 の表）。パスワードだけ通した段階では
`Pleasanter_SessionGuid` しか無く、`users/get` は 401 になる。
どちらも同じ「認証されているか」の判定（`context.Authenticated`）を通るため。**本アプリは何もしなくても、
Pleasanter の 2 要素を終えた人しか通さない**（2.2 の表。`users/get` で TOTP を手で確認済み。
メールのワンタイムパスワードは、`users/get` で端から端までの自動試験 `PleasanterSsoEndToEndTests` が
毎回確かめている。10 章）。

⚠️ **この性質に頼っている。** Pleasanter の版を上げたときは、2.2 の手順で 2 要素の途中が 401 に
なることを確かめ直すこと。メールのワンタイムパスワードは端から端までの試験（`e2e.yml`）が
検証環境の Pleasanter の版で確かめる（版を上げるときは `tools/pleasanter-testenv/Parameters/Security.json` を
新しいイメージから取り直すこと。`tools/pleasanter-testenv/README.md`）。

### 6.2 本アプリ側の 2 要素（SAML と同じ）

`QUESTIONNAIRE_ADMIN_TWOFACTOR` の方針は Pleasanter から来た人にも同じように効く
（[`SAML認証-運用手順書.md`](SAML認証-運用手順書.md) 2 章と同じ判断）。

- **本アプリで 2 要素を登録済みの人は、Pleasanter から来ても本アプリの 2 要素を通す。**
  Pleasanter 側の 2 要素に任せきりにしない。**`disabled` でも省かない**
- **`required` なら、Pleasanter から来た人にも登録させる**
- 2 要素の途中状態から入り終えた後も、Pleasanter の本人の印は引き継がれ、再検証の対象になる
- **締め出し中は 2 要素の登録有無・方針によらず 423 で拒む**（共通仕様 U8）。
  Pending / Session は発行せず、成功扱いで失敗回数や締め出し期限を戻さない。
  応答はパスワードと同じ `{ message }`。未登録と無効も理由を区別しない `401 { message }` にする。
  詳細な理由は操作の記録だけに残す。管理者 0 人の `409 { code: "setup-required" }` は従来どおり

### 6.3 合言葉のログイン

- **ログイン ID とパスワードの入口は既定では残す**
- `QUESTIONNAIRE_ADMIN_PASSWORD_SIGNIN=false` を外部設定へ明示するか、管理画面の SAML 設定の
  「ログイン画面の方式」で隠すと（Issue #1056。外部設定が優先）、
  **SAML か Pleasanter のログインのどちらかが有効な間だけ**、画面と認証 API の両方で塞ぐ
- ⚠️ **両方とも無効なら、塞ぐ指定を警告付きで無視する**（画面から無効にできるため、締め出し防止）
- **JIT で作った利用者はパスワードを持たない**（誰も知らない値を入れる）
- ⚠️ **合言葉を塞ぐ前に、Pleasanter のログインで実際に入り直せることを別のブラウザで確認する**

## 7. 本アプリ側の設定

### 7.1 設定を読む順序

SAML と同じ。**外部設定（環境変数・`App_Data/Parameters` など）→ DB の `PleasanterSsoSettings` → 既定値。**
外部設定で指定した項目は管理画面で「設定で固定されています」と出て編集できない。
更新後にマイグレーション 32 を適用する（自動適用が既定）。

| 鍵 | 意味 | 既定値 |
| --- | --- | --- |
| `QUESTIONNAIRE_PLEASANTERSSO_ENABLED` | 有効にするか | `false` |
| `QUESTIONNAIRE_PLEASANTERSSO_INTERNALBASEURL` | 本アプリのサーバから Pleasanter へ届く URL（**有効時は必須**） | なし |
| `QUESTIONNAIRE_PLEASANTERSSO_LOGINURL` | ブラウザで開く Pleasanter のログイン画面（**有効時は必須**。`/users/login` など） | なし |
| `QUESTIONNAIRE_PLEASANTERSSO_LOGOUTURL` | 本アプリのログアウト後に開く Pleasanter のログアウト画面（`/users/logout` など） | なし（本アプリだけ落とす） |
| `QUESTIONNAIRE_PLEASANTERSSO_COOKIENAMES` | 転送する cookie の名前（**完全一致**、カンマ区切り。分割された `C1`… も対象） | `.AspNetCore.Cookies` |
| `QUESTIONNAIRE_PLEASANTERSSO_UNKNOWNUSER` | 未登録の利用者（`Reject` / `Register`） | `Reject` |
| `QUESTIONNAIRE_PLEASANTERSSO_ALLOWEDDEPTIDS` | 許可する組織 ID（正の整数、カンマまたは改行区切り、64 件・1024 文字以内） | 空 |
| `QUESTIONNAIRE_PLEASANTERSSO_ALLOWEDGROUPIDS` | 許可するグループ ID（形式と上限は組織と同じ） | 空 |
| `QUESTIONNAIRE_PLEASANTERSSO_REGISTERROLE` | JIT で作るときの役割 | `Editor` |
| `QUESTIONNAIRE_PLEASANTERSSO_REVALIDATEMINUTES` | 確かめ直す間隔（分、1〜60） | `5` |
| `QUESTIONNAIRE_PLEASANTERSSO_TIMEOUTSECONDS` | 問い合わせを待つ時間（秒、1〜30） | `5` |
| `QUESTIONNAIRE_PLEASANTERSSO_ALLOWINTERNALHTTP` | 内部 URL に http を許す（`true` / `false`）。**外部設定だけ**（画面・DB には無い） | `false` |

**ログイン画面のボタンの文言は固定。** 「Pleasanter でログイン」を、画面の言語ごとの翻訳で出す（設定では変えられない。Issue #1079）。
旧版の `QUESTIONNAIRE_PLEASANTERSSO_BUTTONLABEL`・`Authentication.json` の `PleasanterSsoButtonLabel`・
Helm の `config.pleasanterSso.buttonLabel` は読まない。環境変数やファイルに指定が残っていると、
起動時に無視した旨の警告を 1 回だけ記録へ出す。**設定から削除すること**（Helm は schema で止まるので、`values` から消す）。
DB の `PleasanterSsoSettings.ButtonLabel` 列は残してあるが、読み書きしない。

- **内部 URL は Pleasanter へ直接つないでよい**（例 `http://127.0.0.1:8080/`。
  http は `QUESTIONNAIRE_PLEASANTERSSO_ALLOWINTERNALHTTP=true` が要る）。cookie はホスト名に
  結び付いた値ではないので、リバースプロキシを経由しなくても Pleasanter は同じ人と判断する。
  Pleasanter をサブパスに置いているなら、そのパスまで含める
- **認証 cookie は分割されることがある**（`.AspNetCore.CookiesC1`、`C2` …）。名前は完全一致で、分割した分も既定のままで送れる。
  旧版の既定にあった `Pleasanter_SessionGuid` は送らない。Pleasanter の cookie 名を変えている場合だけ書き換える
- **`users/get` で 403 が返ったときは入れない**（2.3）。本アプリの Pleasanter 接続設定は使わない
- **`REGISTERROLE` は通常の 4 役割だけ。** `Administrator` は起動時・設定の保存・実行時で拒否し、
  画面の選択肢にも出さない。既存設定にある場合は更新前に通常の役割へ変更する。
  設定名・既定値・既存の管理者の役割は変更しない。
  移行手順は [設定パラメータ一覧](設定パラメータ一覧.md) の「外部ログインの JIT 役割の制限」を参照
- **外部設定の書き間違いは起動時に落とす**（英語のメッセージを出して起動しない）。
  DB の値は保存時に検証するので、読めない値は保存されない

### 7.2 管理画面から設定する

1. `Administrator` で管理画面へログインする
2. 上部の **Pleasanter ログイン設定** を開く
3. 内部 URL・ログイン画面・（必要なら）ログアウト画面を入力する
4. 同じブラウザで Pleasanter にログインしてから **Pleasanter に問い合わせる**（接続の試験）を押し、
   本人が返ることと、そのログイン ID の管理者が本アプリに居ることを確かめる
5. 未登録の利用者の扱いと役割を確認し、**有効にする** に印を付けて **保存する**
6. 操作の記録で `PUT /api/admin/pleasanter-sso/settings` が成功していること（`changedFields`）を確認する
7. 別のブラウザで本アプリのログイン画面を開き、Pleasanter のログインで入れることを確かめる

### 7.3 自分でログアウトした直後

ログイン画面は開いたときに一度だけ黙って確かめるので、Pleasanter にログインしたままだと
本アプリからログアウトしても入り直してしまう。**これを避けるため、Pleasanter のログインが有効な構成で
本アプリからログアウトすると、ブラウザ（localStorage）に印を置き、自動では確かめない。**
「Pleasanter でログイン」ボタンを押すと印は外れる。Pleasanter からもログアウトさせたいときは
`LOGOUTURL` を設定する。

### 7.4 組織・グループで利用者を制限する（Issue #505）

管理画面の「許可する組織 ID」「許可するグループ ID」に Pleasanter の ID を入力する。
**いずれかの組織またはグループに所属していれば許可する（OR）。** 名前や組織コードでは照合しない。
組織は利用者の `DeptId` と一致するものだけを許可する。組織の階層はたどらない。
グループは直接のユーザーメンバー、組織メンバー、子グループのメンバーを含む。無効なグループは許可しない。

| 設定 | 登録済みの利用者 | 未登録の利用者（自動登録 ON） |
| --- | --- | --- |
| 組織・グループとも空 | 従来どおりログイン可能 | **登録せず拒否** |
| どちらかに指定あり | 所属一致が必要 | 所属一致した場合だけ登録 |
| 所属を取得できない・応答が不正 | 拒否 | 登録せず拒否 |

**既存環境への影響:** これまで許可先を指定せず自動登録していた環境では、更新後は新規登録されない。
自動登録を続ける場合は、対象の組織かグループを管理画面または外部設定で指定する。
登録済み利用者にも指定した制限が適用されるため、設定前に管理者自身の所属を確認する。
ローカルのパスワード認証・救済ログイン・SAML はこの制限の対象外。

組織・グループの確認は、利用者本人の cookie だけで行う（SessionLink。API キーは使わない。Issue #1171）。
グループは、直接のメンバー・組織経由・入れ子（子グループのメンバーは親グループにも所属）を Pleasanter が展開した結果で判定する。
利用者の API 利用が禁止されている（403）と、所属を取れないので入れない（2.3）。
組織が一致した場合は OR 条件を満たすので、グループを取得する必要はない。

所属はログイン時と既存セッションの再確認時に調べる。所属を外れた人のセッションは、
再確認間隔（既定 5 分）を過ぎた最初の管理 API 要求で終了する。
DB 設定は各インスタンスで最大 30 秒保持するため、設定変更の反映もその分遅れる場合がある。
取得失敗時はセッションを延長しない。許可対象外はログインの入口で `403 / not-allowed`、
取得失敗は `503 / upstream-error` を返し、理由をサーバーログと操作記録へ残す。

子グループを含めて最大 64 グループを確認する。循環は同じグループを再取得しない。
上限超過・欠落したグループ・不正なメンバー形式・権限不足・時間切れは許可しない。
本人確認から所属確認までを、既存の「問い合わせの時間切れ」の 1 回分の予算で行う。

根拠（2026-09-25 確認、Pleasanter 1.5.8.1）:

- [UserApiModel.cs][user-api-model]: `DeptId`。
- [GroupUtilities.cs][group-utilities]:
  `GroupMembers` / `AddMember` / `GroupChildren` / `AddChild` / `GetByApi`。
- 専用 SQL Server 検証環境の標準 API で組織・グループを作成し、`POST /api/users/1/get` の `DeptId`、
  `POST /api/groups/{id}/get` の `GroupMembers: ["User,1,False", "Dept,1,False"]` と
  `GroupChildren: ["Group,1,"]` の形式を確認した（メンバーごとに作成・取得して確認）。
- 実装: SessionLink の `PleasanterSsoClient.EvaluateLoginAccessAsync`（Issue #1171。利用者本人の cookie で所属を取る）、
  本アプリの `Services/PleasanterSsoVerifier.cs`・`Services/PleasanterSsoAuthenticator.cs`、`Migrations/M0033_PleasanterSsoMembership.cs`。
- 試験: SessionLink の試験、本アプリの `PleasanterSsoVerifierTests`・ `PleasanterSsoSessionRevalidatorTests`、
  `tools/screenshots/specs/pleasanter-sso-membership.spec.ts`。後者は専用の空 DB を使い、
  `SSO_MEMBERSHIP_E2E=1`、`QUESTIONNAIRE_BASE_URL`、`SSO_MEMBERSHIP_PLEASANTER_URL`、
  `SSO_MEMBERSHIP_API_KEY` を指定して `npx playwright test specs/pleasanter-sso-membership.spec.ts --project=desktop` で実行する。

## 8. 配置例

いずれも **Pleasanter を `/`、本アプリを `/questionnaire/`** に置き、同じホスト名で配信する例。
本アプリには `QUESTIONNAIRE_PATH_BASE=/questionnaire` を設定し、**プレフィックスは剥がさずに本アプリへ渡す。**
IIS のサブアプリケーションでは PathBase を IIS が渡すので、設定しなくてもよい（しても二重にはならない）。
設定の詳細は [サブパス配置-運用手順書](サブパス配置-運用手順書.md)。

### 8.1 オンプレ IIS（サブアプリケーション）

1. Pleasanter のサイトの下に `questionnaire` アプリケーションを追加し、本アプリを配置する
2. **本アプリ用に別のアプリケーションプールを割り当てる**（ASP.NET Core のインプロセス同士は
   同じプールに同居できない）。同じプールにする場合は本アプリを `OutOfProcess` にする

```xml
<!-- 本アプリの .csproj（同じプールで動かす場合だけ） -->
<PropertyGroup>
  <AspNetCoreHostingModel>OutOfProcess</AspNetCoreHostingModel>
</PropertyGroup>
```

### 8.2 Apache・Nginx（サブディレクトリへのリバースプロキシ）

**設定例は [サブパス配置-運用手順書](サブパス配置-運用手順書.md) の 3.2（Apache）・3.3（Nginx）を使う。**
ここにコピーを置くと食い違うので、設定そのものは載せない。シングルサインオンのために気を付けるのは次の 3 点。

- **Pleasanter は `/` のまま置く**（`pathBase` を設定しない）。Pleasanter の cookie は Pleasanter の PathBase に
  閉じるので、Pleasanter をサブパスに置くと `/questionnaire/` にいる本アプリへ届かない（4.1）
- **`Host` を元のまま渡す**（Apache は `ProxyPreserveHost On`、Nginx は `proxy_set_header Host $host`）。
  ブラウザから見たホスト名が 1 つにそろえば、cookie は両方へ届く
- **本アプリの「内部 URL」（`QUESTIONNAIRE_PLEASANTERSSO_INTERNALBASEURL`）はプロキシを通さず Pleasanter を直接指してよい**
  （例 `http://127.0.0.1:8080`）。本アプリのサーバから Pleasanter へ届けばよい。
  ログイン画面の URL（`LOGINURL`）はブラウザが開くので、プロキシ越しの URL（例 `/users/login`）にする

2026-09-25 に、サブパス配置-運用手順書 3.2・3.3 の例で Nginx 1.29 と Apache httpd 2.4 を立て、
シングルサインオンの往復を確かめた（10 章）。

本アプリの `QUESTIONNAIRE_FORWARDED_NETWORKS` などの転送ヘッダの設定は
[`導入-更新運用手順書.md`](導入-更新運用手順書.md) に従う。

### 8.3 Azure

App Service 2 つを別のホスト名（`*.azurewebsites.net`）で並べる現行の想定構成では、cookie が届かない。
次のいずれかで同じホスト名にまとめる（[サブパス配置-運用手順書](サブパス配置-運用手順書.md) と同じ。出典は参照 2026-09-24）。

| 方式 | 要点 | 注意 |
| --- | --- | --- |
| **App Service（Windows）の仮想アプリケーション** | Pleasanter の App Service の「構成 → パスのマッピング」に `/questionnaire` の仮想アプリケーションを足す。IIS のサブアプリと同じ形で、**追加の部品も費用も要らない** | **Windows のみ。** 仮想アプリは同じワーカープロセスを共有するため**インプロセス同士は同居できない**（ANCM 500.35）。**本アプリを `OutOfProcess` にする**。スケールは Pleasanter と一緒 |
| Azure Front Door（Standard） | ルート `/questionnaire/*` → 本アプリ、`/*` → Pleasanter | 同じカスタムドメインを同じスタンプの 2 つの App Service へは付けられない。origin には既定ホスト名で渡すことになり、**Host から組み立てる絶対 URL** に注意。App Service 側は `AzureFrontDoor.Backend` ＋ `X-Azure-FDID` で直アクセスを塞ぐ |
| Application Gateway v2 | パスベースのルールで同様に振り分け。VNet 内・WAF | Front Door と同じホスト名の注意。固定費が高め |

出典（参照 2026-09-24）:

- <https://learn.microsoft.com/azure/app-service/configure-common#map-a-url-path-to-a-directory>
  （パスのマッピングは Windows のアプリだけ）
- <https://learn.microsoft.com/aspnet/core/host-and-deploy/iis/advanced#sub-applications>
  （インプロセスのサブアプリには別のアプリケーションプールが要る）
- <https://learn.microsoft.com/aspnet/core/test/troubleshoot-azure-iis#50035-ancm-multiple-in-process-applications-in-same-process>
- <https://learn.microsoft.com/aspnet/core/host-and-deploy/iis/out-of-process-hosting>（`AspNetCoreHostingModel`）
- <https://learn.microsoft.com/troubleshoot/azure/app-service/connection-issues-with-ssl-or-tls/troubleshoot-custom-domain-issues-azure-app-service>
- <https://learn.microsoft.com/azure/architecture/best-practices/host-name-preservation>

## 9. トラブルシューティング

サーバのログ（カテゴリ `VehicleVision.PleasanterTools.Questionnaire.Web.Services.PleasanterSessionVerifier`。
SessionLink へ置き換えた後も同じ名前で出す）と操作の記録（`POST /api/admin/pleasanter-sso/check` の `reason`）を見る。
**cookie の値はどちらにも出ない。**

| 症状 | 記録・ログの理由 | 原因と対処 |
| --- | --- | --- |
| ボタンが出ない | — | 無効、または管理者が 0 人（最初の管理者を先に作る）、またはログイン画面の URL が未設定 |
| 別窓でログインしても入れず待ち続ける | 記録なし（未ログイン扱い） | **ホスト名が違う**ため Pleasanter の cookie が本アプリへ届いていない（4.1）。Pleasanter の cookie のパスが本アプリの下に届かない配置（Pleasanter をサブパス）も同じ |
| 認証失敗（401・理由は共通） | `result=unknown-user` | 本アプリに利用者が居ない。先に招待するか、所属を絞って JIT を設定する |
| 同上 | `result=disabled` | 本アプリ側で止められている |
| 一時的な締め出し（423） | `result=locked-out` | 本アプリの締め出し期限まで待つ。外部ログインでも解除されない |
| 「Pleasanter に問い合わせできませんでした」 | `redirect` | 内部 URL が Pleasanter 以外（ログイン画面など）を指している |
| 「Pleasanter の API の利用が許可されていない」（403） | `api-unavailable` | 利用者の API 利用が禁止されている（2.3）。Pleasanter の管理者へ API 利用の許可を依頼する。IP 制限（4.3）・`TokenCheck: true`（4.2）でも起きる |
| 同上 | `unexpected-status` | IP 制限で拒否（4.3）、`TokenCheck: true`（4.2）、内部 URL のパス違い |
| 同上 | `timeout` / `unreachable` | 本アプリのサーバから内部 URL へ届かない。名前解決・ファイアウォール・`TIMEOUTSECONDS` を確認 |
| 同上 | `not-json` / `too-large` | 内部 URL がリバースプロキシのエラーページなどを返している |
| 同上 | `not-single` / `unexpected-shape` / `invalid-row` | 応答が本人 1 行として読めない。内部 URL が Pleasanter の API を指しているかを確認する |
| 使っている途中で急にログアウトされる | ログ「Pleasanter からログアウトされていたため…」 | Pleasanter でログアウトした、または Pleasanter のセッションが切れた（`Session.json` の `RetentionPeriod`） |
| 同上（管理 API が 503） | ログ「Pleasanter に確かめ直せなかったため…」 | 再検証で Pleasanter に届かなかった。**延ばさずに落とす仕様。** Pleasanter の稼働を確認する |
| Pleasanter でログアウトしたら本アプリも即座に落ちた | — | 仕様（4.4）。Pleasanter が本アプリの cookie も消している |
| ログアウトしたのにすぐ入り直してしまう | — | 通常は起きない（7.3 の印）。印を保存できないブラウザ設定では、`LOGOUTURL` を設定して Pleasanter からも落とす |
| 起動しない（英語のメッセージ） | — | 外部設定の値が読めない（URL・数値・列挙・cookie 名）。メッセージの鍵を直す |

## 10. 検証の状況

| 項目 | 状況 |
| --- | --- |
| 本人確認の判定（応答の読み方・時間切れ・cookie の選別・所属の取得） | SessionLink の単体テスト。本アプリのつなぎ（理由の印・403 で代わりの経路へ回らない・許可した所属の判定）は `PleasanterSsoVerifierTests` |
| 設定の読み取り（SessionLink）・優先順位・保存 | 単体テスト（`PleasanterSsoOptionsTests`） |
| 未登録の扱い・本アプリの 2 要素 | 単体テスト（`PleasanterSsoAuthenticatorTests`） |
| 再検証（間隔・別人・ログアウト・接続不可・機能の無効化）と `AdminSessionGuard` への組み込み | 単体テスト（`PleasanterSsoSessionRevalidatorTests`、`AdminSessionGuardTests`） |
| SQL Server の Pleasanter 実機との往復・再検証・本アプリの 2 要素 | 2026-09-24 に手元で確認（2.2。当時の本人確認は拡張 SQL）。`users/get` での往復は下の自動試験で確かめている |
| `users/get`（一般利用者・管理者・未ログイン・`DisableApi`） | 2026-09-25 に実機で確認（2.2）。**代わりの経路は Issue #1171 で廃止**（`DisableApi` は 403 で入れない） |
| `users/get` での往復: 一般の利用者で入れる・本アプリに居ない人は 401・外部設定の項目は画面から変えられない | **自動試験**（`PleasanterSsoEndToEndTests`。`e2e.yml` の SQL Server の job で毎回。検証環境の Pleasanter 1.5.9.1、本アプリは `compose.pleasanter-sso.yaml` で外部設定から有効） |
| Pleasanter でログアウトした後、再検証で締め出される | **自動試験**（同上。間隔は最短の 1 分。本アプリの cookie を持ったままでも入れず、管理 API は 401） |
| Pleasanter の TOTP・メールのワンタイムパスワード | TOTP は 2026-09-25 に `users/get` で実機確認（2.2）。**メールのワンタイムパスワードは自動試験**（同上。パスワードだけ・違うコードでは入れず、正しいコードの後に入れる。コードは Pleasanter の DB から読み、メールの配送そのものは見ていない） |
| 利用者ごとの API 禁止（`DisableApi` 以外の禁止） | **未検証**（`UserSettings.AllowApi` の同じ判定に入る） |
| 複数テナント | **対象外**（テナントと本アプリは 1 対 1 で置く前提。本人の行の `TenantId` をそのまま使う） |
| PostgreSQL・MySQL の Pleasanter | DBMS に依らない（SQL を書かない）が実機では**未検証** |
| ブラウザでの往復（「Pleasanter でログイン」→ 別窓で Pleasanter にログイン → 別窓が閉じて本アプリの 2 要素の登録 → 管理画面） | **自動試験**（スクリーンショットの一式 `tools/screenshots/specs/pleasanter-sso.spec.ts`。未登録の利用者はその場で登録する設定） |
| 設定画面（画面から有効にして保存・固定項目のロック表示） | **自動試験**（同上。ロック表示は応答の `fixedFields` を書き換えて確かめる。サーバ側の固定は `PleasanterSsoEndToEndTests`） |
| ブラウザでの自動確認（ログイン画面を開いただけで入る）・ログアウトの印 | **未検証** |
| サブパス配置: Nginx・Apache（8.2） | **確認済み**（2026-09-25。Docker の Nginx 1.29・Apache httpd 2.4 ＋ Pleasanter 1.5.8.1 ＋ `QUESTIONNAIRE_PATH_BASE=/questionnaire` の本アプリ。下記） |
| サブパス配置: IIS（8.1）・Azure（8.3） | **未検証** |

**Nginx・Apache での確認の結果**（どちらも同じ結果。Pleasanter へのログインと本アプリへの要求は、すべてプロキシ越し）:

| 手順 | 結果 |
| --- | --- |
| Pleasanter にログインしたときの cookie | `.AspNetCore.Cookies`・`Pleasanter_SessionGuid` とも Path `/`（本アプリへ届く） |
| `POST /questionnaire/api/admin/pleasanter-sso/check` | 200（`signedIn`）。管理 API も 200 |
| Pleasanter でログアウトした直後 | 本アプリの cookie（Path `/questionnaire`）は消えずに残る（4.4 の巻き添えは起きない） |
| 再検証の間隔（1 分）の後 | 管理 API が 401 で締め出される |
| 本アプリに未登録の Pleasanter 利用者 | 401（`{ message }`。無効の利用者と同じ） |

[user-api-model]: https://github.com/Implem/Implem.Pleasanter/blob/Pleasanter_1.5.8.1/Implem.Pleasanter/Models/Users/UserApiModel.cs
[group-utilities]: https://github.com/Implem/Implem.Pleasanter/blob/Pleasanter_1.5.8.1/Implem.Pleasanter/Models/Groups/GroupUtilities.cs

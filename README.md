# Add_BreastBig

Unity 2022.3 用。メニュー `わこーのあとりえ → Add_BreastBig` から開きます。
BlenderやPythonのインストール・起動は不要です。処理コードと参照データはこのフォルダ内で完結します。

## 衣装に breast_big を追加

1. Hierarchyの衣装を「衣装」に指定します。
2. 通常は衣装を指定するだけでアバターを自動検出します。必要な場合は「詳細設定」でルート・Body_Base・変形の強さを調整します。
3. 「衣装・アバターにbreast_bigを追加・更新」を押します。

子のSkinnedMeshRendererを処理します。Body_Base、保管用Body_Base_orizin、EditorOnlyのメッシュは対象外です。
元FBX・元Meshは変更せず、Generated内に新しいMeshアセットを保存して割り当てます。
既存のシェイプキー・マテリアル・ボーン・UVは維持し、同名のbreast_bigは新しい変形で置き換えます。
最後にMA Blendshape Syncを自動設定し、breast_bigを含めて衣装とBody_Baseで名前が完全一致するシェイプキーの現在値・変化に追従します。同名項目は重複させず、他の独自マッピングは保持します。Body_Baseにbreast_bigがない場合は、同じ処理内で自動置き換えします。すでにある場合は置き換えません。

## BodyBase置き換え

独立した置き換えボタンはありません。「衣装・アバターにbreast_bigを追加・更新」を押した際、指定したBody_Baseにbreast_bigがない場合だけ自動で置き換えます。衣装処理が失敗・キャンセルされた場合は、自動置き換えも戻します。

- 元のオブジェクトは **Body_Base_orizin** に改名し、**EditorOnly** タグ・非アクティブで保管します。
- 新しいBody_Baseへ、同梱ボディのメッシュ・ウェイト・全69シェイプキーを設定します。
- 元のマテリアル、ボーン参照、コンポーネント、同名シェイプキーの現在値を引き継ぎます。
- アバター内コンポーネントの元Body_Baseへの明示的参照を置き換えます。Transformの階層内部参照は変更しません。
- 同じ親にBody_Base_orizinがある場合は、保管データを上書きせず停止します。
- 同梱のLinaボディに対応するボーン名と、1マテリアル構成が必要です。

どちらの操作もUndoに対応します。Undo後も生成Meshアセットは残します（Redoや別オブジェクトの参照を壊さないため）。
シーン・Prefabの保存は通常どおり行ってください。

## 参照と変形

Wakorie_Vertex内のbody_base.blendとbreast_reference_profile.json.gzを元に、必要な参照をDataへ格納しました。
元ファイルのハッシュはData/provenance.jsonに記録しています。元アドオンのインストール先への依存はありません。

Unity用C#の処理は、4種類の衣装参照面からの距離・重心座標による変形補間、胸下の影響制限、胸中央の追従、接触帯の押し出し、ドレープの平滑化、上限付きの貫通補正を行います。
Unityで分割されたUV/法線境界の同位置頂点も考慮します。
Blender版の全ての後処理を完全再現したものではありません。特に複数衣装間の重なりや独立した装飾の追従は、生成後の形状を確認してください。
ログの「接触候補」は、元は外にあり変形後に肌の内側に入った頂点数であり、面全体の交差判定ではありません。

参照はLinaボディ用です。別体型を自動でLinaに対応させる機能ではありません。基準姿勢で使用してください。



## インストールと更新

Unity 2022.3、VRChat SDK Avatars、Modular Avatarを導入したプロジェクトで使用します。
初回はGitHubのReleasesからAddBreastBig.zipをダウンロードし、Assets内の専用フォルダに展開してください。Data・Editor・.metaを含め、ZIPの内容を一式配置します。

画面の詳細設定とログの間に、現在のバージョン・最新のバージョン・更新ボタンがあります。公開Releaseを自動確認し、「更新」でインストールします。「最新情報を確認」で再確認できます。通信失敗時は現状を維持し、再試行できます。
更新はアドオンのコード・同梱Data・説明・バージョン情報のみを上書きします。Generatedやシーン・Prefabは更新対象外です。更新前のファイルはプロジェクトのLibrary/AddBreastBig/Backupに保存します。

## 開発・バージョン管理

公開先: https://github.com/wako-VRChat/AddBreastBig

version.jsonのversionを更新し、mainへコミットした後、対応するvX.Y.ZタグをpushするとGitHub ActionsがZIPを作成してReleaseへ公開します。初版はv1.0.0です。GeneratedはGit管理・配布から除外しています。

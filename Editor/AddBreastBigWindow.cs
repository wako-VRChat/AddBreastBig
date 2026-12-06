using System;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Wakorie.AddBreastBig
{
    public sealed class AddBreastBigWindow:EditorWindow
    {
        [SerializeField] GameObject clothing;
        [SerializeField] Transform avatar;
        [SerializeField] SkinnedMeshRenderer body;
        [SerializeField] float strength=1;
        bool showAdvanced=false;
        Vector2 scroll;
        readonly List<string> log=new List<string>();
        [MenuItem("わこーのあとりえ/Add_BreastBig")]
        static void Open(){GetWindow<AddBreastBigWindow>("Add_BreastBig").minSize=new Vector2(440,420);}
        void OnEnable(){if(!clothing&&Selection.activeGameObject)SetClothing(Selection.activeGameObject);BreastUpdater.CheckOnce();}
        void SetClothing(GameObject go)
        {
            clothing=go;if(!go)return;var animator=go.GetComponentInParent<Animator>();avatar=animator?animator.transform:go.transform.root;FindBody();
        }
        void FindBody(){if(avatar)body=avatar.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r=>r.name=="Body_Base"&&!r.CompareTag("EditorOnly"));}
        void Write(string s){log.Add(DateTime.Now.ToString("HH:mm:ss")+"  "+s);Repaint();}
        void Run(Action a){try{a();}catch(OperationCanceledException){Write("キャンセルしました。今回の変更は戻しました。");}catch(Exception e){Write("失敗: "+e.Message);Debug.LogException(e);}finally{EditorUtility.ClearProgressBar();}}
        void OnGUI()
        {
            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("BreastBig追加機能",EditorStyles.boldLabel);
            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("アバターの中に入れた服を入れてボタンを押してね！",EditorStyles.wordWrappedLabel);
            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("※1～3分程度かかるときもあります！ご了承ください！",EditorStyles.wordWrappedLabel);
            EditorGUILayout.Space(14);
            EditorGUI.BeginChangeCheck();var c=(GameObject)EditorGUILayout.ObjectField("衣装（Hierarchy）",clothing,typeof(GameObject),true);if(EditorGUI.EndChangeCheck())SetClothing(c);
            EditorGUILayout.Space(6);
            using(new EditorGUI.DisabledScope(!clothing||!avatar||!body||EditorApplication.isPlayingOrWillChangePlaymode))
                if(GUILayout.Button("衣装・アバターにbreast_bigを追加・更新",GUILayout.Height(30)))Run(()=>body=Operations.AddShapes(clothing,avatar,body,strength,Write));
            EditorGUILayout.Space(12);
            showAdvanced=EditorGUILayout.Foldout(showAdvanced,"詳細設定",true);
            if(showAdvanced)
            {
                using(new EditorGUI.IndentLevelScope())
                {
                    if(GUILayout.Button("Hierarchyの選択を衣装に設定"))SetClothing(Selection.activeGameObject);
                    EditorGUI.BeginChangeCheck();avatar=(Transform)EditorGUILayout.ObjectField("アバターのルート",avatar,typeof(Transform),true);if(EditorGUI.EndChangeCheck())FindBody();
                    body=(SkinnedMeshRenderer)EditorGUILayout.ObjectField("Body_Base",body,typeof(SkinnedMeshRenderer),true);
                    strength=EditorGUILayout.Slider("変形の強さ",strength,.01f,1.5f);
                    EditorGUILayout.HelpBox("Linaボディ向けの breast_big 追加。Body_Baseにbreast_bigがなければ自動で置き換え、衣装をMAで追従させます。基準姿勢で実行してください。",MessageType.Info);
                    if(body&&body.sharedMesh&&body.sharedMesh.GetBlendShapeIndex("breast_big")<0)
                        EditorGUILayout.HelpBox("Body_Baseは自動置き換え対象です。元はBody_Base_orizin（EditorOnly・非表示）で保管します。",MessageType.None);
                }
            }
            EditorGUILayout.Space();
            using(new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("現在のバージョン",BreastUpdater.CurrentVersion);
                EditorGUILayout.LabelField("最新のバージョン",BreastUpdater.LatestVersion);
                using(new EditorGUI.DisabledScope(BreastUpdater.Busy||EditorApplication.isPlayingOrWillChangePlaymode||EditorApplication.isCompiling))
                using(new EditorGUILayout.HorizontalScope())
                {
                    if(GUILayout.Button("更新",GUILayout.Height(28)))BreastUpdater.Update();
                    if(GUILayout.Button("最新情報を確認",GUILayout.Height(28)))BreastUpdater.Check();
                }
                if(!string.IsNullOrEmpty(BreastUpdater.Status))EditorGUILayout.LabelField(BreastUpdater.Status,EditorStyles.wordWrappedMiniLabel);
            }
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("ログ",EditorStyles.boldLabel);
            scroll=EditorGUILayout.BeginScrollView(scroll);foreach(string s in log)EditorGUILayout.SelectableLabel(s,EditorStyles.wordWrappedLabel,GUILayout.MinHeight(32));EditorGUILayout.EndScrollView();
            EditorGUILayout.LabelField("変更はUndo可能。生成メッシュはアドオン内のGeneratedへ保存。",EditorStyles.miniLabel);
        }
    }
}

using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Wakorie.AddBreastBig
{
    public sealed class BreastBrushWindow:EditorWindow
    {
        const string Shape="breast_big";
        enum Brush { Pull, Inflate, Smooth }
        Brush brush;
        float pullStrength=.7f,inflateStrength=.4f,pullRadius=.06f,inflateRadius=.06f;
        float smoothStrength=.4f,smoothRadius=.06f;
        bool symmetry=true,connected=false,paused,oldToolsHidden,ownsTools;
        [SerializeField] Transform frame;
        [SerializeField] SkinnedMeshRenderer body;
        [Serializable] sealed class Draft { public SkinnedMeshRenderer renderer;public Mesh source;public Vector3[] delta; }
        [SerializeField] List<Draft> drafts=new List<Draft>();
        [SerializeField] bool draftDirty;
        Material influenceMaterial;
        Hit strokeHit;
        Target bodyPreview;
        Surface bodySurface;
        readonly List<Target> targets=new List<Target>();
        readonly Stack<Vector3[][]> undo=new Stack<Vector3[][]>(),redo=new Stack<Vector3[][]>();
        Vector3[][] strokeStart;
        float[][] pullA,pullB;
        Plane dragPlane;
        Vector3 dragStart,strokeCenter;
        Vector2 lastMouse;
        int control;
        bool dragging,changedStroke;
        string message="";
        Vector2 targetScroll;
        float Radius=>brush==Brush.Pull?pullRadius:brush==Brush.Inflate?inflateRadius:smoothRadius;
        float Strength=>brush==Brush.Pull?pullStrength:brush==Brush.Inflate?inflateStrength:smoothStrength;

        sealed class Target:IDisposable
        {
            internal SkinnedMeshRenderer renderer;
            internal Mesh source,previewMesh,overlayMesh;
            internal Color[] influenceColors;
            internal GameObject preview;
            internal MeshCollider collider;
            internal Vector3[] delta,other,positions;
            internal Matrix4x4[] skin;
            internal int[] islands,triangles;
            internal bool oldHidden;
            internal Dictionary<string,float> weights;
            internal Target(SkinnedMeshRenderer r,Transform frame)
            {
                renderer=r;source=r.sharedMesh;oldHidden=r.forceRenderingOff;
                try
                {
                    int shape=source.GetBlendShapeIndex(Shape);
                    delta=shape>=0?BreastBrushGeometry.ShapeAt(source,shape,100):new Vector3[source.vertexCount];
                    other=source.vertices;weights=new Dictionary<string,float>();
                    for(int s=0;s<source.blendShapeCount;s++)
                    {
                        string name=source.GetBlendShapeName(s);float w=r.GetBlendShapeWeight(s);weights[name]=w;
                        if(s==shape||Mathf.Approximately(w,0))continue;
                        var d=BreastBrushGeometry.ShapeAt(source,s,w);for(int i=0;i<other.Length;i++)other[i]+=d[i];
                    }
                    skin=new SkinSpace(r,frame).matrices;positions=new Vector3[other.Length];triangles=source.triangles;
                    islands=BreastBrushGeometry.Islands(source.vertices,triangles);
                    previewMesh=Object.Instantiate(source);previewMesh.name=r.name+" (breast_big preview)";previewMesh.hideFlags=HideFlags.HideAndDontSave;previewMesh.ClearBlendShapes();
                    preview=new GameObject("BreastBig Preview: "+r.name){hideFlags=HideFlags.HideAndDontSave,layer=r.gameObject.layer};
                    preview.transform.SetParent(frame,false);
                    preview.AddComponent<MeshFilter>().sharedMesh=previewMesh;
                    var mr=preview.AddComponent<MeshRenderer>();mr.sharedMaterials=r.sharedMaterials;mr.shadowCastingMode=r.shadowCastingMode;mr.receiveShadows=r.receiveShadows;
                    collider=preview.AddComponent<MeshCollider>();
                    Rebuild();r.forceRenderingOff=true;
                }
                catch{Dispose();throw;}
            }
            internal void Rebuild()
            {
                for(int i=0;i<positions.Length;i++)positions[i]=skin[i].MultiplyPoint3x4(other[i]+delta[i]);
                collider.sharedMesh=null;previewMesh.vertices=positions;previewMesh.RecalculateNormals();
                if(previewMesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord0))previewMesh.RecalculateTangents();
                previewMesh.RecalculateBounds();collider.sharedMesh=previewMesh;
                if(overlayMesh){overlayMesh.vertices=positions;overlayMesh.bounds=previewMesh.bounds;}
            }
            public void Dispose(){if(renderer)renderer.forceRenderingOff=oldHidden;if(preview)Object.DestroyImmediate(preview);if(previewMesh)Object.DestroyImmediate(previewMesh);if(overlayMesh)Object.DestroyImmediate(overlayMesh);}
        }
        struct Hit { internal int target,island;internal Vector3 point,normal; }

        internal static void OpenSelection()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)return;
            var existing=Resources.FindObjectsOfTypeAll<BreastBrushWindow>().FirstOrDefault();
            if(existing){existing.Focus();EditorUtility.DisplayDialog("手動調整","開いている編集を保存または破棄してから、別の対象を選択してください。","OK");return;}
            var renderers=Selection.gameObjects.Where(go=>!EditorUtility.IsPersistent(go)&&go.scene.IsValid())
                .SelectMany(go=>go.GetComponentsInChildren<SkinnedMeshRenderer>(true)).Distinct()
                .Where(r=>r.sharedMesh&&!r.CompareTag("EditorOnly")&&r.sharedMesh.GetBlendShapeIndex(Shape)>=0).ToArray();
            if(renderers.Length==0){EditorUtility.DisplayDialog("手動調整","Hierarchyから、生成済みbreast_bigを持つ衣装を選択してください。親オブジェクトや複数選択にも対応します。","OK");return;}
            var roots=renderers.Select(r=>AvatarRoot(r.transform)).Distinct().ToArray();
            if(roots.Length!=1){EditorUtility.DisplayDialog("手動調整","同じアバター内の衣装を選択してください。","OK");return;}
            var window=CreateInstance<BreastBrushWindow>();window.titleContent=new GUIContent("BreastBig 手動調整");window.minSize=new Vector2(430,650);window.frame=roots[0];
            try
            {
                foreach(var r in renderers)window.targets.Add(new Target(r,window.frame));
                window.body=window.frame.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r=>r.name=="Body_Base"&&!r.CompareTag("EditorOnly"));
                window.SetBody();window.oldToolsHidden=Tools.hidden;window.ownsTools=true;Tools.hidden=true;
                window.Show();SceneView.RepaintAll();
            }
            catch(Exception e){window.Cleanup();Object.DestroyImmediate(window);EditorUtility.DisplayDialog("手動調整を開始できません",e.Message,"OK");Debug.LogException(e);}
        }
        static Transform AvatarRoot(Transform t)
        {
            var parents=t.GetComponentsInParent<Transform>(true);
            return parents.FirstOrDefault(p=>p.GetComponents<Component>().Any(c=>c&&c.GetType().Name=="VRCAvatarDescriptor"))
                ??parents.LastOrDefault(p=>p.GetComponent<Animator>())??t.root;
        }
        void OnEnable(){SceneView.duringSceneGui+=SceneGUI;EditorApplication.playModeStateChanged+=PlayMode;AssemblyReloadEvents.beforeAssemblyReload+=BeforeReload;EditorApplication.delayCall+=ResumeDraft;}
        void BeforeReload()
        {
            drafts=targets.Select(t=>new Draft{renderer=t.renderer,source=t.source,delta=(Vector3[])t.delta.Clone()}).ToList();
            draftDirty=hasUnsavedChanges||changedStroke;Cleanup();
        }
        void ResumeDraft()
        {
            if(!this||drafts.Count==0||targets.Count>0||!frame)return;
            try
            {
                foreach(var d in drafts)
                {
                    if(!d.renderer||d.renderer.sharedMesh!=d.source)throw new InvalidOperationException("再読み込み中に対象が変わりました。元メッシュは変更していません。");
                    var t=new Target(d.renderer,frame);targets.Add(t);t.delta=d.delta;t.Rebuild();
                }
                SetBody();oldToolsHidden=Tools.hidden;ownsTools=true;Tools.hidden=true;hasUnsavedChanges=draftDirty;drafts.Clear();SceneView.RepaintAll();
            }
            catch(Exception e){Cleanup();message=e.Message;}
        }
        void PlayMode(PlayModeStateChange change)
        {
            if(change!=PlayModeStateChange.ExitingEditMode)return;
            if(hasUnsavedChanges||dragging){EditorApplication.isPlaying=false;message="手動調整を保存または破棄してから再生してください。";Repaint();return;}
            Close();
        }
        void OnDisable(){SceneView.duringSceneGui-=SceneGUI;EditorApplication.playModeStateChanged-=PlayMode;AssemblyReloadEvents.beforeAssemblyReload-=BeforeReload;EditorApplication.delayCall-=ResumeDraft;Cleanup();}
        void Cleanup()
        {
            if(dragging&&GUIUtility.hotControl==control)GUIUtility.hotControl=0;dragging=false;
            foreach(var t in targets)t.Dispose();targets.Clear();bodyPreview?.Dispose();bodyPreview=null;
            if(influenceMaterial)Object.DestroyImmediate(influenceMaterial);
            if(ownsTools){Tools.hidden=oldToolsHidden;ownsTools=false;}SceneView.RepaintAll();
        }
        void SetBody()
        {
            bodyPreview?.Dispose();bodyPreview=null;bodySurface=null;
            if(!body||!body.sharedMesh||!body.transform.IsChildOf(frame))return;
            var target=targets.FirstOrDefault(t=>t.renderer==body);
            if(target==null){bodyPreview=new Target(body,frame);target=bodyPreview;}
            bodySurface=new Surface((Vector3[])target.positions.Clone(),target.triangles);
        }
        void OnGUI()
        {
            EditorGUILayout.Space(8);EditorGUILayout.LabelField("生成後シェイプキー手動調整",EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Sceneビューで衣装をなぞって調整します。breast_big＝100でプレビュー中です。保存するまで元メッシュは変更しません。",MessageType.Info);
            if(targets.Count==0){EditorGUILayout.HelpBox("編集を開始するには、メイン画面で対象を選び直してください。",MessageType.Info);return;}
            EditorGUILayout.LabelField("編集対象："+targets.Count+"メッシュ / "+frame.name);
            targetScroll=EditorGUILayout.BeginScrollView(targetScroll,GUILayout.Height(Mathf.Min(65,targets.Count*20+5)));
            foreach(var t in targets)EditorGUILayout.LabelField("・"+(t.renderer?t.renderer.name:"削除済み"));EditorGUILayout.EndScrollView();
            EditorGUILayout.Space(8);
            using(new EditorGUI.DisabledScope(dragging))
            {
                brush=(Brush)GUILayout.Toolbar((int)brush,new[]{"引っ張りブラシ","膨らみブラシ","歪み直しブラシ"},GUILayout.Height(32));
                EditorGUILayout.LabelField(brush==Brush.Pull?"左ドラッグで、画面に沿ってつかんだ部分を動かします。":brush==Brush.Inflate?"左クリック・ドラッグで、素体の外側へ押し広げます。":"近くの頂点の変形量をならします。元の形状や厚みは直接スムーズしません。",EditorStyles.wordWrappedLabel);
                float strength=EditorGUILayout.Slider("強度",Strength,.01f,1);
                float radius=EditorGUILayout.Slider("影響範囲（半径 cm）",Radius*100,.2f,30)*.01f;
                if(brush==Brush.Pull){pullStrength=strength;pullRadius=radius;}else if(brush==Brush.Inflate){inflateStrength=strength;inflateRadius=radius;}else{smoothStrength=strength;smoothRadius=radius;}
                using(new EditorGUI.DisabledScope(brush==Brush.Smooth))
                {
                    bool value=EditorGUILayout.ToggleLeft("繋がっている頂点だけに影響",brush==Brush.Smooth?false:connected);
                    if(brush!=Brush.Smooth)connected=value;
                }
                EditorGUILayout.LabelField(brush==Brush.Smooth?"歪み直しは接続を問わず、選択メッシュ間でも近い頂点を参照します。":connected?"触れたパーツのつながりに限定（UVの切れ目は連結扱い）":"範囲内の別パーツ・厚み・他の選択メッシュにも影響",EditorStyles.wordWrappedMiniLabel);
                symmetry=GUILayout.Toggle(symmetry,symmetry?"左右対称：ON（クリックでOFF）":"左右対称：OFF（クリックでON）","Button",GUILayout.Height(26));
                EditorGUILayout.LabelField("対称面はアバターの中央（ローカルX＝0）。左右の形が違っても空間的に反映します。",EditorStyles.wordWrappedMiniLabel);
                EditorGUI.BeginChangeCheck();body=(SkinnedMeshRenderer)EditorGUILayout.ObjectField("外側方向の基準となる素体",body,typeof(SkinnedMeshRenderer),true);
                if(EditorGUI.EndChangeCheck())try{SetBody();}catch(Exception e){message=e.Message;}
                if(brush==Brush.Inflate&&bodySurface==null)EditorGUILayout.HelpBox("膨らみブラシには同じアバター内の素体メッシュを指定してください。",MessageType.Warning);
                paused=EditorGUILayout.ToggleLeft("編集を一時停止（Sceneの選択・操作を優先）",paused);
            }
            EditorGUILayout.Space(8);
            using(new EditorGUILayout.HorizontalScope())
            {
                using(new EditorGUI.DisabledScope(undo.Count==0||dragging))if(GUILayout.Button("戻す"))RestoreHistory(undo,redo);
                using(new EditorGUI.DisabledScope(redo.Count==0||dragging))if(GUILayout.Button("やり直す"))RestoreHistory(redo,undo);
            }
            EditorGUILayout.LabelField("Alt＋ドラッグ：視点移動 ／ Ctrl＋Z：戻す ／ Esc：ドラッグを取消",EditorStyles.wordWrappedMiniLabel);
            if(!string.IsNullOrEmpty(message))EditorGUILayout.HelpBox(message,MessageType.Info);
            EditorGUILayout.Space(10);
            using(new EditorGUI.DisabledScope(dragging))
            {
                if(GUILayout.Button("保存して終了",GUILayout.Height(34))&&Apply()){hasUnsavedChanges=false;Close();}
                if(GUILayout.Button("変更を破棄して終了")&&(!hasUnsavedChanges||EditorUtility.DisplayDialog("変更を破棄","この編集ウィンドウでの調整を破棄しますか？","破棄","戻る"))){hasUnsavedChanges=false;Close();}
            }
            Keyboard(Event.current);
        }
        Vector3[][] Snapshot()=>targets.Select(t=>(Vector3[])t.delta.Clone()).ToArray();
        void Restore(Vector3[][] data){for(int i=0;i<targets.Count;i++){targets[i].delta=(Vector3[])data[i].Clone();targets[i].Rebuild();}SceneView.RepaintAll();Repaint();}
        void RestoreHistory(Stack<Vector3[][]> from,Stack<Vector3[][]> to){if(from.Count==0)return;to.Push(Snapshot());Restore(from.Pop());hasUnsavedChanges=true;}
        bool Keyboard(Event e)
        {
            if(e.type!=EventType.KeyDown)return false;
            if(e.keyCode==KeyCode.Escape&&dragging){Restore(strokeStart);EndStroke(false);e.Use();return true;}
            if(!dragging&&(e.control||e.command)&&e.keyCode==KeyCode.Z){if(e.shift)RestoreHistory(redo,undo);else RestoreHistory(undo,redo);e.Use();return true;}
            return false;
        }
        bool Pick(Ray ray,out Hit hit)
        {
            hit=default;float nearest=float.PositiveInfinity;bool found=false;
            for(int i=0;i<targets.Count;i++)
            {
                var t=targets[i];RaycastHit h;
                if(!t.collider||!t.collider.Raycast(ray,out h,1000)||h.distance>=nearest)continue;
                int triangle=h.triangleIndex*3;if(triangle<0||triangle>=t.triangles.Length)continue;
                nearest=h.distance;found=true;hit=new Hit{target=i,island=t.islands[t.triangles[triangle]],point=frame.InverseTransformPoint(h.point),normal=h.normal};
            }return found;
        }
        Hit MirrorHit(Vector3 point)
        {
            var result=new Hit{target=-1,point=BreastBrushGeometry.Mirror(point)};float best=Radius*Radius;
            for(int t=0;t<targets.Count;t++)for(int i=0;i<targets[t].positions.Length;i++)
            {
                float d=(targets[t].positions[i]-result.point).sqrMagnitude;
                if(d<best){best=d;result.target=t;result.island=targets[t].islands[i];}
            }return result;
        }
        float Weight(int target,int vertex,Hit hit)
        {
            if(brush!=Brush.Smooth&&connected&&(target!=hit.target||targets[target].islands[vertex]!=hit.island))return 0;
            return BreastBrushGeometry.Falloff(Vector3.Distance(targets[target].positions[vertex],hit.point),Radius);
        }
        void SceneGUI(SceneView view)
        {
            if(targets.Count==0||!frame||EditorApplication.isPlayingOrWillChangePlaymode)return;
            if(targets.Any(t=>!t.renderer||t.renderer.sharedMesh!=t.source)){message="対象のメッシュが変更されました。保存せず終了して、対象を選び直してください。";paused=true;Repaint();return;}
            var e=Event.current;if(Keyboard(e))return;
            view.wantsMouseMove=true;
            if(dragging&&e.type==EventType.MouseUp&&e.button==0){EndStroke(true);e.Use();return;}
            if(paused||e.alt)return;
            control=GUIUtility.GetControlID("BreastBigBrush".GetHashCode(),FocusType.Passive);
            if(e.type==EventType.Layout)HandleUtility.AddDefaultControl(control);
            Ray ray=HandleUtility.GUIPointToWorldRay(e.mousePosition);Hit hit;bool found=Pick(ray,out hit);
            if(e.type==EventType.Repaint)
            {
                if(found||(dragging&&brush==Brush.Pull))DrawBrush(view,dragging&&brush==Brush.Pull?strokeHit:hit);
            }
            if(e.type==EventType.MouseMove){view.Repaint();return;}
            if(e.type==EventType.MouseDown&&e.button==0&&found)
            {
                if(brush==Brush.Inflate&&bodySurface==null)return;
                GUIUtility.hotControl=control;dragging=true;changedStroke=false;strokeStart=Snapshot();lastMouse=e.mousePosition;strokeCenter=hit.point;strokeHit=hit;
                dragPlane=new Plane(view.camera.transform.forward,frame.TransformPoint(hit.point));float distance;
                dragStart=dragPlane.Raycast(ray,out distance)?ray.GetPoint(distance):frame.TransformPoint(hit.point);
                if(brush==Brush.Pull)
                {
                    var mirror=MirrorHit(hit.point);pullA=new float[targets.Count][];pullB=new float[targets.Count][];
                    for(int t=0;t<targets.Count;t++){pullA[t]=new float[targets[t].delta.Length];pullB[t]=new float[targets[t].delta.Length];for(int i=0;i<pullA[t].Length;i++){pullA[t][i]=Weight(t,i,hit);pullB[t][i]=symmetry?Weight(t,i,mirror):0;}}
                }
                else if(brush==Brush.Smooth)Smooth(hit,Strength*.35f);
                else Inflate(hit,Radius*.035f*Strength);
                e.Use();
            }
            else if(e.type==EventType.MouseDrag&&dragging&&GUIUtility.hotControl==control)
            {
                if(brush==Brush.Pull)
                {
                    float distance;if(dragPlane.Raycast(ray,out distance))Pull(frame.InverseTransformVector(ray.GetPoint(distance)-dragStart)*Strength);
                }
                else if(found)
                {
                    float travel=Mathf.Min((e.mousePosition-lastMouse).magnitude,25);
                    if(brush==Brush.Smooth)Smooth(hit,1-Mathf.Exp(-travel*.08f*Strength));
                    else Inflate(hit,travel*Radius*.004f*Strength);
                }
                lastMouse=e.mousePosition;e.Use();view.Repaint();
            }
        }
        void Pull(Vector3 movement)
        {
            Vector3 mirrored=BreastBrushGeometry.Mirror(movement);
            for(int t=0;t<targets.Count;t++)
            {
                bool changed=false;var item=targets[t];
                for(int i=0;i<item.delta.Length;i++)
                {
                    Vector3 d=BreastBrushGeometry.Combine(movement,pullA[t][i],mirrored,pullB[t][i]);
                    if(pullA[t][i]==0&&pullB[t][i]==0)continue;
                    item.delta[i]=strokeStart[t][i]+item.skin[i].inverse.MultiplyVector(d);changed=true;
                }
                if(changed)item.Rebuild();
            }
            changedStroke=movement.sqrMagnitude>1e-14f;SceneView.RepaintAll();
        }
        void Smooth(Hit hit,float amount)
        {
            if(amount<=0)return;
            // Snapshot every selected mesh before writing any result. Shared avatar space
            // lets disconnected parts and different bone weights use the same field.
            var points=new List<Vector3>();var deltas=new List<Vector3>();var weights=new List<float>();
            var mirror=MirrorHit(hit.point);
            foreach(var item in targets)
                for(int i=0;i<item.delta.Length;i++)
                {
                    points.Add(item.skin[i].MultiplyPoint3x4(item.other[i]));
                    deltas.Add(item.skin[i].MultiplyVector(item.delta[i]));
                }
            for(int t=0;t<targets.Count;t++)for(int i=0;i<targets[t].delta.Length;i++)
                weights.Add(Mathf.Max(Weight(t,i,hit),symmetry?Weight(t,i,mirror):0));
            var result=BreastBrushSmoothing.Apply(points.ToArray(),deltas.ToArray(),weights.ToArray(),Radius*.5f,amount);
            int index=0;
            foreach(var item in targets)
            {
                bool changed=false;
                for(int i=0;i<item.delta.Length;i++,index++)
                {
                    if(weights[index]<=0)continue;
                    var next=item.skin[i].inverse.MultiplyVector(result[index]);
                    if((next-item.delta[i]).sqrMagnitude<1e-16f)continue;
                    item.delta[i]=next;changed=true;
                }
                if(changed){item.Rebuild();changedStroke=true;}
            }
            SceneView.RepaintAll();
        }
        void Inflate(Hit hit,float amount)
        {
            if(amount<=0)return;
            Vector3 direction=bodySurface.Nearest(hit.point).normal;
            if(direction.sqrMagnitude<.5f)return;
            var mirrored=MirrorHit(hit.point);Vector3 move=direction*amount,mirrorMove=BreastBrushGeometry.Mirror(move);
            for(int t=0;t<targets.Count;t++)
            {
                var item=targets[t];bool changed=false;
                for(int i=0;i<item.delta.Length;i++)
                {
                    float a=Weight(t,i,hit),b=symmetry?Weight(t,i,mirrored):0;if(a==0&&b==0)continue;
                    // One outward direction per dab: inner and outer cloth surfaces move together.
                    item.delta[i]+=item.skin[i].inverse.MultiplyVector(BreastBrushGeometry.Combine(move,a,mirrorMove,b));changed=true;
                }
                if(changed){item.Rebuild();changedStroke=true;}
            }
            SceneView.RepaintAll();
        }
        void EndStroke(bool keep)
        {
            if(keep&&changedStroke){undo.Push(strokeStart);redo.Clear();hasUnsavedChanges=true;saveChangesMessage="手動調整を保存しますか？保存しない場合、この編集での変更を破棄します。";}
            dragging=false;strokeStart=null;GUIUtility.hotControl=0;Repaint();SceneView.RepaintAll();
        }
        void DrawBrush(SceneView view,Hit hit)
        {
            var mirror=MirrorHit(hit.point);
            DrawInfluence(hit,mirror);
            Handles.BeginGUI();
            try
            {
                // Called only on Repaint: automatic GUILayout has no Layout pass here.
                float y=view.position.height-95;
                GUI.Box(new Rect(12,y,460,60),GUIContent.none,EditorStyles.helpBox);
                GUI.Label(new Rect(20,y+7,444,20),"水色→黄色：実際の影響度 ／ 橙色：左右対称側");
                GUI.Label(new Rect(20,y+29,444,20),dragging&&brush==Brush.Pull?"つかんだ頂点と影響度を固定して表示中":"マウス位置で操作したときの影響範囲を表示中");
            }
            finally{Handles.EndGUI();}
        }
        void DrawInfluence(Hit hit,Hit mirror)
        {
            if(!influenceMaterial)
            {
                var shader=Shader.Find("Hidden/Wakorie/BreastBrushInfluence");
                if(!shader){message="影響範囲の表示用Shaderを読み込み中です。";return;}
                influenceMaterial=new Material(shader){hideFlags=HideFlags.HideAndDontSave};
            }
            for(int t=0;t<targets.Count;t++)
            {
                var item=targets[t];
                if(!item.overlayMesh)
                {
                    item.overlayMesh=new Mesh{name="BreastBig influence",hideFlags=HideFlags.HideAndDontSave,indexFormat=item.source.indexFormat};
                    item.overlayMesh.vertices=item.positions;item.overlayMesh.triangles=item.triangles;
                    item.influenceColors=new Color[item.positions.Length];
                }
                for(int i=0;i<item.positions.Length;i++)
                {
                    float direct=dragging&&brush==Brush.Pull?pullA[t][i]:Weight(t,i,hit);
                    float reflected=symmetry?(dragging&&brush==Brush.Pull?pullB[t][i]:Weight(t,i,mirror)):0;
                    float w=Mathf.Max(direct,reflected);
                    Color color=reflected>direct?Color.Lerp(new Color(1,.3f,0),new Color(1,.85f,.1f),w):Color.Lerp(new Color(0,.65f,1),Color.yellow,w);
                    color.a=w>0?Mathf.Lerp(.18f,.85f,w):0;
                    item.influenceColors[i]=color;
                }
                item.overlayMesh.colors=item.influenceColors;
                if(influenceMaterial.SetPass(0))Graphics.DrawMeshNow(item.overlayMesh,frame.localToWorldMatrix);
            }
        }
        public override void SaveChanges(){if(Apply())base.SaveChanges();}
        public override void DiscardChanges(){hasUnsavedChanges=false;base.DiscardChanges();}
        bool Apply()
        {
            if(!hasUnsavedChanges)return true;
            var saved=new List<string>();int group=0;
            try
            {
                if(targets.Any(t=>!t.renderer||t.renderer.sharedMesh!=t.source))throw new InvalidOperationException("編集中に対象メッシュが変わりました。保存せず終了して、選択し直してください。");
                string folder=Data.Root+"/Generated";if(!AssetDatabase.IsValidFolder(folder))AssetDatabase.CreateFolder(Data.Root,"Generated");
                Undo.IncrementCurrentGroup();group=Undo.GetCurrentGroup();Undo.SetCurrentGroupName("BreastBig 手動調整を保存");
                foreach(var t in targets)
                {
                    var mesh=Operations.ShapeMesh(t.source,t.delta);string safe=string.Concat(t.renderer.name.Select(c=>Path.GetInvalidFileNameChars().Contains(c)?'_':c));
                    if(safe.Length>70)safe=safe.Substring(0,70);
                    string path=AssetDatabase.GenerateUniqueAssetPath(folder+"/"+safe+"_breast_big_manual.asset");
                    try{AssetDatabase.CreateAsset(mesh,path);saved.Add(path);}catch{if(!AssetDatabase.Contains(mesh))Object.DestroyImmediate(mesh);throw;}
                    t.renderer.forceRenderingOff=t.oldHidden;
                    Undo.RegisterCompleteObjectUndo(t.renderer,"BreastBig 手動調整を保存");t.renderer.sharedMesh=mesh;
                    for(int i=0;i<mesh.blendShapeCount;i++){float w;t.renderer.SetBlendShapeWeight(i,t.weights.TryGetValue(mesh.GetBlendShapeName(i),out w)?w:0);}
                    var bounds=t.renderer.localBounds;bounds.Encapsulate(mesh.bounds.min);bounds.Encapsulate(mesh.bounds.max);t.renderer.localBounds=bounds;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(t.renderer);EditorUtility.SetDirty(t.renderer);EditorSceneManager.MarkSceneDirty(t.renderer.gameObject.scene);
                }
                AssetDatabase.SaveAssets();Undo.CollapseUndoOperations(group);hasUnsavedChanges=false;return true;
            }
            catch(Exception e){if(group!=0)Undo.RevertAllDownToGroup(group);foreach(string p in saved)AssetDatabase.DeleteAsset(p);foreach(var t in targets)if(t.renderer)t.renderer.forceRenderingOff=true;message="保存できませんでした: "+e.Message;Debug.LogException(e);return false;}
        }
    }
}

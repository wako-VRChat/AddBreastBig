using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Unity.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using nadena.dev.modular_avatar.core;
using Object=UnityEngine.Object;

namespace Wakorie.AddBreastBig
{
    internal static class Operations
    {
        internal static void Validate(Transform frame)
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("再生モードを終了してください。");
            if(!frame||EditorUtility.IsPersistent(frame)||!frame.gameObject.scene.IsValid())throw new InvalidOperationException("Hierarchy上のアバターを指定してください。");
        }
        internal static Vector3[] ReferenceVertices(SkinnedMeshRenderer r,Transform frame)
        {
            return new SkinSpace(r,frame).vertices;
        }
        internal static Surface BodySurface(SkinnedMeshRenderer r,Transform frame)
        {
            if(!r||!r.sharedMesh)return null;var mesh=r.sharedMesh;int index=mesh.GetBlendShapeIndex("breast_big");if(index<0)return null;
            var d=new Vector3[mesh.vertexCount];int f=mesh.GetBlendShapeFrameCount(index)-1;float w=mesh.GetBlendShapeFrameWeight(index,f);
            if(w<=0)return null;mesh.GetBlendShapeFrameVertices(index,f,d,null,null);
            var bodySpace=new SkinSpace(r,frame);
            d=d.Select((v,i)=>Data.ToReference(bodySpace.matrices[i].MultiplyVector(v))*100/w).ToArray();
            // Unity -> reference changes handedness.
            var t=mesh.triangles;for(int i=0;i<t.Length;i+=3){int x=t[i+1];t[i+1]=t[i+2];t[i+2]=x;}
            return new Surface(bodySpace.vertices,t,d);
        }
        internal static Mesh ShapeMesh(Mesh source,Vector3[] delta)
        {
            var mesh=Object.Instantiate(source);string baseName=source.name;int suffix=baseName.IndexOf("_breast_big",StringComparison.Ordinal);if(suffix>=0)baseName=baseName.Substring(0,suffix);mesh.name=baseName+"_breast_big";mesh.ClearBlendShapes();
            var dv=new Vector3[source.vertexCount];var dn=new Vector3[dv.Length];var dt=new Vector3[dv.Length];
            for(int s=0;s<source.blendShapeCount;s++)
            {
                if(new string(source.GetBlendShapeName(s).Where(char.IsLetterOrDigit).ToArray()).Equals("breastbig",StringComparison.OrdinalIgnoreCase))continue;
                for(int f=0;f<source.GetBlendShapeFrameCount(s);f++)
                {source.GetBlendShapeFrameVertices(s,f,dv,dn,dt);mesh.AddBlendShapeFrame(source.GetBlendShapeName(s),source.GetBlendShapeFrameWeight(s,f),dv,dn,dt);}
            }
            // Compute changes in normals/tangents, preserving the source custom base normals.
            var scratch=Object.Instantiate(source);
            try
            {
                scratch.ClearBlendShapes();scratch.RecalculateNormals();scratch.RecalculateTangents();var bn=scratch.normals;var bt=scratch.tangents;
                scratch.vertices=source.vertices.Select((p,i)=>p+delta[i]).ToArray();scratch.RecalculateNormals();scratch.RecalculateTangents();var sn=scratch.normals;var st=scratch.tangents;
                for(int i=0;i<dn.Length;i++){dn[i]=sn[i]-bn[i];dt[i]=st.Length==dn.Length&&bt.Length==dn.Length?(Vector3)(st[i]-bt[i]):Vector3.zero;}
                mesh.AddBlendShapeFrame("breast_big",100,delta,dn,dt);
                var bounds=source.bounds;foreach(var p in scratch.vertices)bounds.Encapsulate(p);mesh.bounds=bounds;
            }
            finally{Object.DestroyImmediate(scratch);}return mesh;
        }
        static Dictionary<string,float> Weights(SkinnedMeshRenderer r)
        {
            var result=new Dictionary<string,float>();for(int i=0;i<r.sharedMesh.blendShapeCount;i++)result[r.sharedMesh.GetBlendShapeName(i)]=r.GetBlendShapeWeight(i);return result;
        }
        static void Assign(SkinnedMeshRenderer r,Mesh mesh,Dictionary<string,float> weights)
        {
            r.sharedMesh=mesh;
            for(int i=0;i<mesh.blendShapeCount;i++){float w;r.SetBlendShapeWeight(i,weights.TryGetValue(mesh.GetBlendShapeName(i),out w)?w:0);}
            Bounds b=r.localBounds;b.Encapsulate(mesh.bounds.min);b.Encapsulate(mesh.bounds.max);r.localBounds=b;
            PrefabUtility.RecordPrefabInstancePropertyModifications(r);EditorUtility.SetDirty(r);
        }
        static string Save(Mesh mesh)
        {
            string root=Data.Root+"/Generated";if(!AssetDatabase.IsValidFolder(root))AssetDatabase.CreateFolder(Data.Root,"Generated");
            string name=string.Concat(mesh.name.Select(c=>Path.GetInvalidFileNameChars().Contains(c)?'_':c));
            if(name.Length>80)name=name.Substring(0,80);
            string path=AssetDatabase.GenerateUniqueAssetPath(root+"/"+name+".asset");AssetDatabase.CreateAsset(mesh,path);if(!AssetDatabase.Contains(mesh))throw new IOException("生成メッシュを保存できませんでした: "+path);return path;
        }
        internal static int ConfigureBreastSync(SkinnedMeshRenderer clothing,SkinnedMeshRenderer body)
        {
            var names=Enumerable.Range(0,clothing.sharedMesh.blendShapeCount)
                .Select(clothing.sharedMesh.GetBlendShapeName)
                .Where(name=>body.sharedMesh.GetBlendShapeIndex(name)>=0).ToArray();
            if(names.Length==0)return 0;
            var common=new HashSet<string>(names,StringComparer.Ordinal);
            var sync=clothing.GetComponent<ModularAvatarBlendshapeSync>();
            if(!sync)sync=Undo.AddComponent<ModularAvatarBlendshapeSync>(clothing.gameObject);
            Undo.RecordObject(sync,"Sync matching blendshapes");
            Undo.RecordObject(clothing,"Sync matching blendshape weights");
            var serialized=new SerializedObject(sync);
            var bindings=serialized.FindProperty("Bindings");
            // Replace shared local shapes once; retain unrelated custom mappings.
            for(int i=bindings.arraySize-1;i>=0;i--)
            {
                var b=bindings.GetArrayElementAtIndex(i);string local=b.FindPropertyRelative("LocalBlendshape").stringValue;
                if(string.IsNullOrWhiteSpace(local))local=b.FindPropertyRelative("Blendshape").stringValue;
                if(common.Contains(local))bindings.DeleteArrayElementAtIndex(i);
            }
            foreach(string name in names)
            {
            int index=bindings.arraySize;bindings.InsertArrayElementAtIndex(index);
            var binding=bindings.GetArrayElementAtIndex(index);
            binding.FindPropertyRelative("LocalBlendshape").stringValue=name;
            binding.FindPropertyRelative("Blendshape").stringValue=name;
            var reference=binding.FindPropertyRelative("ReferenceMesh");
            reference.FindPropertyRelative("referencePath").stringValue=new AvatarObjectReference(body.gameObject).referencePath;
            reference.FindPropertyRelative("targetObject").objectReferenceValue=body.gameObject;
            }
            serialized.ApplyModifiedProperties(); // Invokes MA validation/rebinding for editor preview.
            foreach(string name in names)
                clothing.SetBlendShapeWeight(clothing.sharedMesh.GetBlendShapeIndex(name),body.GetBlendShapeWeight(body.sharedMesh.GetBlendShapeIndex(name)));
            PrefabUtility.RecordPrefabInstancePropertyModifications(sync);
            PrefabUtility.RecordPrefabInstancePropertyModifications(clothing);
            return names.Length;
        }
        internal static SkinnedMeshRenderer AddShapes(GameObject clothing,Transform frame,SkinnedMeshRenderer body,float strength,Action<string> log)
        {
            Validate(frame);if(!clothing||EditorUtility.IsPersistent(clothing)||!clothing.transform.IsChildOf(frame))throw new InvalidOperationException("アバター内のHierarchy上の衣装を選んでください。");
            if(!body||!body.sharedMesh||!body.transform.IsChildOf(frame)||body.CompareTag("EditorOnly"))
                throw new InvalidOperationException("アバター内の追従元の Body_Base を指定してください。");
            var renderers=clothing.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r=>r.sharedMesh&&r!=body&&!r.CompareTag("EditorOnly")&&r.name!="Body_Base"&&r.name!="Body_Base_orizin").ToArray();
            if(renderers.Length==0)throw new InvalidOperationException("衣装内に対象のSkinnedMeshRendererがありません。");
            Undo.IncrementCurrentGroup();int group=Undo.GetCurrentGroup();Undo.SetCurrentGroupName("Add breast_big");var saved=new List<string>();var transient=new List<Mesh>();
            var timer=System.Diagnostics.Stopwatch.StartNew();
            try
            {
                if(body.sharedMesh.GetBlendShapeIndex("breast_big")<0)
                {
                    log("Body_Baseにbreast_bigがないため、自動で置き換えます。");
                    body=ReplaceBody(body,frame,log);
                    saved.Add(AssetDatabase.GetAssetPath(body.sharedMesh));
                }
                ClothingSetup.Prepare(clothing,body,log);
                var bodySurface=BodySurface(body,frame);
                var profile=new Profile();
                var deformer=new Deformer(profile,strength,bodySurface);
                int changed=0;var pending=new List<LayerFit.Item>();
                foreach(var r in renderers)
                {
                    var space=new SkinSpace(r,frame);var original=space.vertices;var result=deformer.Generate(original,r.sharedMesh.triangles,p=>
                    {if(EditorUtility.DisplayCancelableProgressBar("Add_BreastBig",r.name,p))throw new OperationCanceledException();});
                    if(deformer.affected==0){log(r.name+": 胸付近の変形対象なし（胸シェイプ追加をスキップ）");continue;}
                    int hanging=deformer.DrapeHangingParts(original,result,r.sharedMesh.triangles,s=>log(r.name+": "+s));if(hanging>0)log(r.name+": 形状・接続・接触から垂下パーツを "+hanging+"件検出");
                    pending.Add(new LayerFit.Item{renderer=r,space=space,original=original,result=result});
                    log(r.name+": 変形対象 "+deformer.affected+"頂点 / 身体接触候補 "+deformer.remaining);
                }
                foreach(var item in pending)deformer.GuardTriangles(item.original,item.result,item.renderer.sharedMesh.triangles);
                // Layer contacts are solved after thickness and ornament reconstruction.
                foreach(var item in pending){var r=item.renderer;if(deformer.PreserveOrnament(item.original,item.result,r.name))log(r.name+": 名称・寸法・取付位置から小型装飾の形状を保持");ThicknessFit.Preserve(item,bodySurface,log);}
                LacingFit.Resolve(pending,profile,log);
                log("基本変形・形状保持: "+timer.Elapsed.TotalSeconds.ToString("F2")+"秒");
                FinalFit.Resolve(pending,bodySurface,strength,log,false,profile);
                // Finish narrow taut spans after contact correction so local pushes cannot kink them again.
                StripFit.Resolve(pending,bodySurface,strength,log);
                // Spend the remaining one-minute budget on actual surface contacts after strip fitting.
                if(pending.Count>0&&timer.Elapsed.TotalSeconds<53){var external=ContactPolish.External(frame,clothing,body,strength);ContactPolish.Resolve(pending,bodySurface,strength,log,Math.Min(Math.Min(18,Math.Max(4,timer.Elapsed.TotalSeconds*.5)),Math.Max(0,55-timer.Elapsed.TotalSeconds)),external,profile);}
                foreach(var item in pending){var r=item.renderer;var delta=item.result.Select((p,i)=>item.space.ToLocalDelta(i,p-item.original[i])).ToArray();
                    var mesh=ShapeMesh(r.sharedMesh,delta);transient.Add(mesh);saved.Add(Save(mesh));
                    var weights=Weights(r);Undo.RecordObject(r,"Add breast_big");Assign(r,mesh,weights);changed++;
                }
                int synced=0;
                foreach(var r in renderers)
                {
                    int count=ConfigureBreastSync(r,body);synced+=count;
                    if(count>0)log(r.name+": 同名シェイプキー "+count+"件をBody_Baseに同期");
                }
                if(changed>0||synced>0){AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(frame.gameObject.scene);}
                log("合計処理時間: "+timer.Elapsed.TotalSeconds.ToString("F2")+"秒（保存を含む）");
                Undo.FlushUndoRecordObjects();Undo.CollapseUndoOperations(group);log("完了: 胸シェイプ更新 "+changed+"メッシュ / 同名シェイプキー同期 "+synced+"件（breast_bigを含む）。");
                return body;
            }
            catch{Undo.RevertAllDownToGroup(group);foreach(string p in saved)AssetDatabase.DeleteAsset(p);foreach(var m in transient)if(m&&!AssetDatabase.Contains(m))Object.DestroyImmediate(m);throw;}
            finally{EditorUtility.ClearProgressBar();}
        }
        internal static Mesh LoadBody(SkinnedMeshRenderer target,Transform frame)
        {
            var mesh=new Mesh{name="Body_Base_breast_big",indexFormat=IndexFormat.UInt32};
            try
            {
                using(var r=Data.Open("BodyBase"))
                {
                    Matrix4x4 matrix=target.worldToLocalMatrix*frame.localToWorldMatrix;
                    Vector3[] v=Data.Vectors(r);mesh.vertices=v.Select(p=>matrix.MultiplyPoint3x4(Data.FromReference(p))).ToArray();
                    Matrix4x4 normalMatrix=matrix.inverse.transpose;
                    var baseNormals=Data.Vectors(r);
                    var localNormals=baseNormals.Select(p=>normalMatrix.MultiplyVector(Data.FromReference(p)).normalized).ToArray();mesh.normals=localNormals;
                    int uvCount=r.ReadInt32();
                    for(int channel=0;channel<uvCount;channel++)
                    {int n=r.ReadInt32();var uv=new List<Vector2>(n);for(int i=0;i<n;i++)uv.Add(new Vector2(r.ReadSingle(),r.ReadSingle()));if(channel<8)mesh.SetUVs(channel,uv);}
                    var triangles=Data.Ints(r);for(int i=0;i<triangles.Length;i+=3){int x=triangles[i+1];triangles[i+1]=triangles[i+2];triangles[i+2]=x;}mesh.triangles=triangles;
                    int boneCount=r.ReadInt32();var map=new int[boneCount];var bones=target.bones;
                    for(int i=0;i<boneCount;i++)
                    {
                        string name=Data.Text(r);var matches=Enumerable.Range(0,bones.Length).Where(j=>bones[j]&&bones[j].name==name).ToArray();
                        if(matches.Length!=1)throw new InvalidOperationException("BodyBaseのボーン参照を特定できません: "+name+"。Linaボディ用の骨構成が必要です。");map[i]=matches[0];
                    }
                    int count=r.ReadInt32();var counts=new byte[count];var weights=new List<BoneWeight1>();
                    for(int i=0;i<count;i++)
                    {
                        int n=r.ReadInt32();if(n>255)throw new InvalidDataException("ボーン数上限超過");counts[i]=(byte)n;var row=new List<BoneWeight1>();
                        for(int j=0;j<n;j++)row.Add(new BoneWeight1{boneIndex=map[r.ReadInt32()],weight=r.ReadSingle()});weights.AddRange(row.OrderByDescending(w=>w.weight));
                    }
                    mesh.bindposes=target.sharedMesh.bindposes;
                    using(var c=new NativeArray<byte>(counts,Allocator.Temp))using(var w=new NativeArray<BoneWeight1>(weights.ToArray(),Allocator.Temp))mesh.SetBoneWeights(c,w);
                    int shapes=r.ReadInt32();
                    for(int i=0;i<shapes;i++)
                    {
                        string name=Data.Text(r);var delta=Data.Vectors(r).Select(p=>matrix.MultiplyVector(Data.FromReference(p))).ToArray();
                        var normalDelta=Data.Vectors(r).Select((p,j)=>normalMatrix.MultiplyVector(Data.FromReference(baseNormals[j]+p)).normalized-localNormals[j]).ToArray();
                        mesh.AddBlendShapeFrame(name,100,delta,normalDelta,null);
                    }
                    mesh.RecalculateBounds();mesh.RecalculateTangents();
                }
                BreastHeadWeights.Restore(mesh,target,target);
                return mesh;
            }
            catch{Object.DestroyImmediate(mesh);throw;}
        }
        internal static SkinnedMeshRenderer ReplaceBody(SkinnedMeshRenderer old,Transform frame,Action<string> log)
        {
            Validate(frame);
            if(!old||!old.sharedMesh||EditorUtility.IsPersistent(old)||!old.transform.IsChildOf(frame)||old.transform==frame)throw new InvalidOperationException("アバター内のBody_Baseを指定してください。");
            if(old.name!="Body_Base")throw new InvalidOperationException("置き換え元は Body_Base という名前のオブジェクトを指定してください。");
            if(old.sharedMaterials.Length!=1)throw new InvalidOperationException("BodyBaseは1マテリアル構成に対応しています。複数マテリアルの割り当ては自動変更できません。");
            if(old.transform.parent.Find("Body_Base_orizin"))throw new InvalidOperationException("Body_Base_orizinがすでに存在します。元データを確認し、再実行前にバックアップ名を変更してください。");
            Mesh mesh=LoadBody(old,frame);string path=null;Undo.IncrementCurrentGroup();int group=Undo.GetCurrentGroup();Undo.SetCurrentGroupName("Replace Body_Base");
            try
            {
                path=Save(mesh);var weights=Weights(old);
                var go=Object.Instantiate(old.gameObject,old.transform.parent);go.name="Body_Base";go.transform.SetSiblingIndex(old.transform.GetSiblingIndex()+1);
                Undo.RegisterCreatedObjectUndo(go,"Replace Body_Base");var replacement=go.GetComponent<SkinnedMeshRenderer>();Assign(replacement,mesh,weights);
                // Redirect explicit MA/renderer references; animation paths continue to address Body_Base.
                var redirects=new Dictionary<Object,Object>{{old.gameObject,go},{old.transform,go.transform},{old,replacement}};
                foreach(var component in frame.GetComponentsInChildren<Component>(true))
                {
                    // Never edit Transform's serialized parent/children: those are Unity's structural links,
                    // not user references. Editing m_Children corrupts the hierarchy and Undo state.
                    if(!component||component is Transform||component.transform.IsChildOf(old.transform)||component.transform.IsChildOf(go.transform))continue;
                    var serialized=new SerializedObject(component);var property=serialized.GetIterator();bool changed=false;
                    while(property.Next(true))
                    {
                        if(property.propertyType!=SerializedPropertyType.ObjectReference||property.propertyPath=="m_Script"||property.propertyPath=="m_GameObject"||property.propertyPath=="m_PrefabInstance"||property.propertyPath=="m_CorrespondingSourceObject"||property.propertyPath=="m_PrefabAsset")continue;
                        Object value=property.objectReferenceValue,replacementValue;if(!value||!redirects.TryGetValue(value,out replacementValue))continue;
                        if(!changed)Undo.RecordObject(component,"Redirect Body_Base");changed=true;property.objectReferenceValue=replacementValue;
                    }
                    if(changed){serialized.ApplyModifiedProperties();PrefabUtility.RecordPrefabInstancePropertyModifications(component);}
                }
                Undo.RecordObject(old.gameObject,"Keep original Body_Base");old.name="Body_Base_orizin";old.tag="EditorOnly";old.gameObject.SetActive(false);
                PrefabUtility.RecordPrefabInstancePropertyModifications(old.gameObject);
                AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(frame.gameObject.scene);Undo.FlushUndoRecordObjects();Undo.CollapseUndoOperations(group);
                log("Body_Baseを置き換えました。元は Body_Base_orizin / EditorOnly / 非表示 で保管しました。");return replacement;
            }
            catch{Undo.RevertAllDownToGroup(group);if(path!=null)AssetDatabase.DeleteAsset(path);else Object.DestroyImmediate(mesh);throw;}
        }
    }
}

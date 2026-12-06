using System;using System.Linq;using UnityEngine;using UnityEditor;
namespace Wakorie.AddBreastBig {
 internal static class ClothingSetup {
 internal static void Prepare(GameObject clothing,SkinnedMeshRenderer body,Action<string> log){
 var transforms=clothing.GetComponentsInChildren<Transform>(true);
 foreach(var r in clothing.GetComponentsInChildren<SkinnedMeshRenderer>(true)){
 if(!r.sharedMesh)continue;var src=PrefabUtility.GetCorrespondingObjectFromOriginalSource(r);var sourceMesh=src&&src.sharedMesh?src.sharedMesh:r.sharedMesh;string path=AssetDatabase.GetAssetPath(sourceMesh);if(!path.EndsWith(".fbx",StringComparison.OrdinalIgnoreCase))continue;
 var model=AssetDatabase.LoadAssetAtPath<GameObject>(path);if(!model)continue;var modelRenderer=model.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(m=>m.sharedMesh==sourceMesh);if(!modelRenderer||modelRenderer.bones.Length!=r.sharedMesh.bindposes.Length)continue;
 if(r.bones.Length!=r.sharedMesh.bindposes.Length){
 var existing=r.bones.Where(b=>b).Distinct().ToArray();var modelBones=modelRenderer.bones;
 Func<string,string> canonical=n=>n.Split('(')[0].Replace("_","").Replace(" ","").ToLowerInvariant();
 var sourceHip=modelBones.FirstOrDefault(b=>b&&canonical(b.name)=="hips");var targetHip=existing.FirstOrDefault(b=>canonical(b.name)=="hips");
 if(sourceHip&&targetHip){var alignment=targetHip.localToWorldMatrix*sourceHip.worldToLocalMatrix;var used=new System.Collections.Generic.HashSet<Transform>();var repaired=new Transform[modelBones.Length];bool valid=true;float worst=0;
 for(int i=0;i<modelBones.Length;i++){var bone=modelBones[i];if(!bone){valid=false;break;}var position=alignment.MultiplyPoint3x4(bone.position);var candidates=existing.Where(b=>!used.Contains(b)).Select(b=>new{bone=b,distance=Vector3.Distance(b.position,position),name=canonical(b.name)==canonical(bone.name)}).Where(c=>c.distance<(c.name ? .04f : .018f)).OrderBy(c=>c.distance-(c.name ? .01f : 0)).ToArray();if(candidates.Length==0){log(r.name+": 骨照合の候補不足: "+bone.name+" expected="+position);valid=false;break;}var chosen=candidates[0];repaired[i]=chosen.bone;used.Add(chosen.bone);worst=Mathf.Max(worst,chosen.distance);}
 if(valid){Undo.RecordObject(r,"Repair inconsistent skin bindings");r.bones=repaired;PrefabUtility.RecordPrefabInstancePropertyModifications(r);log(r.name+": 不整合なボーン配列をFBX・骨名・相対位置から修復。最大距離="+worst);continue;}
 }
 log(r.name+": ボーン数とバインドポーズ数が不一致。対応候補を一意に決められません。");
 }
 var mapped=modelRenderer.bones.Select(b=>b?transforms.Where(t=>t.name==b.name).ToArray():new Transform[0]).ToArray();if(mapped.Any(a=>a.Length!=1))continue;var expected=mapped.Select(a=>a[0]).ToArray();if(expected.SequenceEqual(r.bones))continue;
 Undo.RecordObject(r,"Repair skin bone order");r.bones=expected;PrefabUtility.RecordPrefabInstancePropertyModifications(r);log(r.name+": FBXのボーン順序に合わせ参照を修復");
 }
 Func<string,string> key=n=>n.Split('(')[0].Replace("_","").ToLowerInvariant();var offsets=new System.Collections.Generic.List<Vector3>();
 foreach(string name in new[]{"hips","spine","chest","neck"}){var dst=body.bones.Where(b=>b&&key(b.name)==name).Distinct().ToArray();var src=transforms.Where(b=>key(b.name)==name).ToArray();if(dst.Length==1&&src.Length==1)offsets.Add(dst[0].position-src[0].position);}
 if(offsets.Count>=3){var delta=offsets.Aggregate(Vector3.zero,(a,b)=>a+b)/offsets.Count;if(delta.magnitude>.02f&&delta.magnitude<2&&offsets.All(d=>(d-delta).magnitude<.005f)){Undo.RecordObject(clothing.transform,"Align clothing skeleton");clothing.transform.position+=delta;PrefabUtility.RecordPrefabInstancePropertyModifications(clothing.transform);log(clothing.name+": 共通骨の位置に衣装を整列 "+delta);}}
 }
 }
}

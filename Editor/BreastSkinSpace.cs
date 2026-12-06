using System;using UnityEngine;
namespace Wakorie.AddBreastBig {
 // Bone matrices are the rendering-space authority. BakeMesh(false) omits the
 // renderer scale and cannot be transformed back with localToWorldMatrix unchanged.
 internal sealed class SkinSpace {
 internal readonly Matrix4x4[] matrices;internal readonly Vector3[] vertices;
 internal SkinSpace(SkinnedMeshRenderer r,Transform frame){var mesh=r.sharedMesh;var v=mesh.vertices;matrices=new Matrix4x4[v.Length];vertices=new Vector3[v.Length];var fallback=frame.worldToLocalMatrix*r.localToWorldMatrix;var poses=mesh.bindposes;var bones=r.bones;var bm=new Matrix4x4[poses.Length];for(int j=0;j<bm.Length;j++)bm[j]=j<bones.Length&&bones[j]?frame.worldToLocalMatrix*bones[j].localToWorldMatrix*poses[j]:fallback;
 int limit=r.quality==SkinQuality.Bone1?1:r.quality==SkinQuality.Bone2?2:r.quality==SkinQuality.Bone4?4:(int)QualitySettings.skinWeights;if(limit<=0)limit=255;
 using(var counts=mesh.GetBonesPerVertex())using(var weights=mesh.GetAllBoneWeights()){int cursor=0;for(int i=0;i<v.Length;i++){var m=Matrix4x4.zero;float sum=0;int n=i<counts.Length?counts[i]:0;for(int k=0;k<n;k++){var bw=weights[cursor++];if(k>=limit||bw.boneIndex>=bm.Length)continue;var b=bm[bw.boneIndex];for(int q=0;q<16;q++)m[q]+=b[q]*bw.weight;sum+=bw.weight;}if(sum<.001f)m=fallback;else for(int q=0;q<16;q++)m[q]/=sum;if(Mathf.Abs(m.determinant)<1e-12f)throw new InvalidOperationException("スキニング行列が特異です: "+r.name);matrices[i]=m;vertices[i]=Data.ToReference(m.MultiplyPoint3x4(v[i]));}}
 }
 internal Vector3 ToLocalDelta(int i,Vector3 d)=>matrices[i].inverse.MultiplyVector(Data.FromReference(d));
 }
}

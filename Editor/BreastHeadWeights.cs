using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Collections;
using UnityEngine;

namespace Wakorie.AddBreastBig
{
    internal static class BreastHeadWeights
    {
        // Transfer only the original Head-influenced neck region. Topology can differ
        // between the bundled body and the original FBX, so interpolate on its surface.
        internal static int Restore(Mesh destination,SkinnedMeshRenderer target,SkinnedMeshRenderer original)
        {
            if(!destination||!original||!original.sharedMesh)return 0;
            var source=original.sharedMesh;var sourceBones=original.bones;var targetBones=target.bones;
            var heads=new HashSet<int>(Enumerable.Range(0,sourceBones.Length).Where(i=>sourceBones[i]&&sourceBones[i].name.Equals("Head",StringComparison.OrdinalIgnoreCase)));
            if(heads.Count==0)return 0;
            var sourceRows=Rows(source);var destRows=Rows(destination);
            var headWeights=sourceRows.Select(row=>row.Where(w=>heads.Contains(w.boneIndex)).Sum(w=>w.weight)).ToArray();
            if(!headWeights.Any(w=>w>0))return 0;
            // Mesh rest positions, not BakeMesh: current poses and active shapes must not affect matching.
            var vertices=source.vertices.Select(p=>original.transform.TransformPoint(p)).ToArray();
            var surface=new Surface(vertices,source.triangles);
            float tolerance=Mathf.Max(.00001f,(original.transform.TransformVector(source.bounds.size)).magnitude*.002f);
            var mapping=Enumerable.Range(0,sourceBones.Length).Select(i=>Array.IndexOf(targetBones,sourceBones[i])).ToArray();
            var points=destination.vertices;int changed=0;
            for(int i=0;i<points.Length;i++)
            {
                var hit=surface.Nearest(target.transform.TransformPoint(points[i]));
                if(hit.distance>tolerance)continue;
                int a=surface.triangles[hit.triangle*3],b=surface.triangles[hit.triangle*3+1],c=surface.triangles[hit.triangle*3+2];
                float head=headWeights[a]*hit.bary.x+headWeights[b]*hit.bary.y+headWeights[c]*hit.bary.z;
                if(head<=.000001f)continue;
                var row=new Dictionary<int,float>();
                Add(row,sourceRows[a],hit.bary.x,mapping);Add(row,sourceRows[b],hit.bary.y,mapping);Add(row,sourceRows[c],hit.bary.z,mapping);
                float total=row.Values.Sum();if(total<=0)throw new InvalidOperationException("首のウェイトを復元できませんでした。");
                destRows[i]=row.Where(w=>w.Value>0).Select(w=>new BoneWeight1{boneIndex=w.Key,weight=w.Value/total}).OrderByDescending(w=>w.weight).ToArray();changed++;
            }
            if(changed>0)
            {
                using(var counts=new NativeArray<byte>(destRows.Select(r=>checked((byte)r.Length)).ToArray(),Allocator.Temp))
                using(var weights=new NativeArray<BoneWeight1>(destRows.SelectMany(r=>r).ToArray(),Allocator.Temp))destination.SetBoneWeights(counts,weights);
            }
            return changed;
        }
        static void Add(Dictionary<int,float> result,BoneWeight1[] row,float amount,int[] mapping)
        {
            if(amount<=0)return;
            foreach(var w in row)
            {
                if(w.weight<=0)continue;
                int bone=mapping[w.boneIndex];if(bone<0)throw new InvalidOperationException("首のウェイト参照先ボーンが置き換え素体にありません。");
                float value;result.TryGetValue(bone,out value);result[bone]=value+w.weight*amount;
            }
        }
        internal static BoneWeight1[][] Rows(Mesh mesh)
        {
            var counts=mesh.GetBonesPerVertex();var weights=mesh.GetAllBoneWeights();
            try
            {
                var result=new BoneWeight1[mesh.vertexCount][];int offset=0;
                for(int i=0;i<result.Length;i++){result[i]=new BoneWeight1[counts[i]];for(int j=0;j<counts[i];j++)result[i][j]=weights[offset++];}
                return result;
            }
            finally{counts.Dispose();weights.Dispose();}
        }
    }
}

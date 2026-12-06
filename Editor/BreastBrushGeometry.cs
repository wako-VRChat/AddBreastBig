using System;
using System.Collections.Generic;
using UnityEngine;

namespace Wakorie.AddBreastBig
{
    internal static class BreastBrushGeometry
    {
        internal static Vector3 Mirror(Vector3 p) => new Vector3(-p.x,p.y,p.z);
        internal static float Falloff(float distance,float radius)
        {
            float t=Mathf.Clamp01(1-distance/Mathf.Max(radius,.0001f));return t*t*(3-2*t);
        }
        internal static Vector3 Combine(Vector3 a,float wa,Vector3 b,float wb)
        {
            float sum=wa+wb;return sum>0?(a*wa+b*wb)*(Mathf.Max(wa,wb)/sum):Vector3.zero;
        }
        // Triangle islands include welded UV/normal seams, preventing cracks along duplicated vertices.
        internal static int[] Islands(Vector3[] vertices,int[] triangles)
        {
            int[] parent=new int[vertices.Length];for(int i=0;i<parent.Length;i++)parent[i]=i;
            Func<int,int> find=null;find=i=>{while(parent[i]!=i){parent[i]=parent[parent[i]];i=parent[i];}return i;};
            Action<int,int> join=(a,b)=>{parent[find(a)]=find(b);};
            for(int i=0;i<triangles.Length;i+=3){join(triangles[i],triangles[i+1]);join(triangles[i+1],triangles[i+2]);}
            var welded=new Dictionary<Vector3Int,int>();
            for(int i=0;i<vertices.Length;i++)
            {
                var v=vertices[i];var key=new Vector3Int(Mathf.RoundToInt(v.x*1000000),Mathf.RoundToInt(v.y*1000000),Mathf.RoundToInt(v.z*1000000));
                int other;if(welded.TryGetValue(key,out other))join(i,other);else welded[key]=i;
            }
            for(int i=0;i<parent.Length;i++)parent[i]=find(i);return parent;
        }
        internal static Vector3[] ShapeAt(Mesh mesh,int shape,float weight)
        {
            var result=new Vector3[mesh.vertexCount];int count=mesh.GetBlendShapeFrameCount(shape);if(count==0||Mathf.Approximately(weight,0))return result;
            int hi=0;while(hi<count-1&&mesh.GetBlendShapeFrameWeight(shape,hi)<weight)hi++;
            var upper=new Vector3[result.Length];mesh.GetBlendShapeFrameVertices(shape,hi,upper,null,null);
            float upperWeight=mesh.GetBlendShapeFrameWeight(shape,hi);
            if(hi==0){float factor=Mathf.Abs(upperWeight)>.00001f?weight/upperWeight:0;for(int i=0;i<result.Length;i++)result[i]=upper[i]*factor;return result;}
            mesh.GetBlendShapeFrameVertices(shape,hi-1,result,null,null);float lower=mesh.GetBlendShapeFrameWeight(shape,hi-1);
            float t=Mathf.Abs(upperWeight-lower)>.00001f?(weight-lower)/(upperWeight-lower):1;
            for(int i=0;i<result.Length;i++)result[i]=Vector3.LerpUnclamped(result[i],upper[i],t);return result;
        }
    }
}

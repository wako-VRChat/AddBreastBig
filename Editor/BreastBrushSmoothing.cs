using System;
using System.Collections.Generic;
using UnityEngine;

namespace Wakorie.AddBreastBig
{
    internal static class BreastBrushSmoothing
    {
        // Sample the displacement field in the pre-breast_big space. Using the
        // already distorted positions would stop separated seams finding each other.
        internal static Vector3[] Apply(Vector3[] positions,Vector3[] deltas,float[] influence,float radius,float strength)
        {
            if(positions.Length!=deltas.Length||influence.Length!=deltas.Length)throw new ArgumentException("Vertex array lengths differ");
            var result=(Vector3[])deltas.Clone();
            if(radius<=0||strength<=0)return result;
            var cells=new Dictionary<Vector3Int,List<int>>();
            for(int i=0;i<positions.Length;i++)
            {
                var key=Cell(positions[i],radius);List<int> bucket;
                if(!cells.TryGetValue(key,out bucket))cells.Add(key,bucket=new List<int>());
                bucket.Add(i);
            }
            float inverseRadius=1/radius;
            for(int i=0;i<positions.Length;i++)
            {
                if(influence[i]<=0)continue;
                var key=Cell(positions[i],radius);Vector3 sum=Vector3.zero;float total=0;
                for(int x=-1;x<=1;x++)for(int y=-1;y<=1;y++)for(int z=-1;z<=1;z++)
                {
                    List<int> bucket;if(!cells.TryGetValue(key+new Vector3Int(x,y,z),out bucket))continue;
                    foreach(int j in bucket)
                    {
                        float distance=(positions[j]-positions[i]).magnitude*inverseRadius;
                        if(distance>=1)continue;
                        // Smooth compact spatial kernel; no topology or surface-normal filter.
                        float k=1-distance;float w=k*k*(1+2*distance);
                        sum+=deltas[j]*w;total+=w;
                    }
                }
                if(total>0)result[i]=Vector3.Lerp(deltas[i],sum/total,Mathf.Clamp01(strength)*Mathf.Clamp01(influence[i]));
            }
            return result;
        }
        static Vector3Int Cell(Vector3 p,float size)=>new Vector3Int((int)Math.Floor(p.x/size),(int)Math.Floor(p.y/size),(int)Math.Floor(p.z/size));
    }
}

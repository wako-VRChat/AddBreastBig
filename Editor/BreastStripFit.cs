using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Wakorie.AddBreastBig
{
    internal static class StripFit
    {
        // Geometry only: narrow connected bands in the frontal chest region.
        // Projected width excludes cups, bows and garment panels, even in one renderer.
        internal static void Resolve(List<LayerFit.Item> items,Surface body,float strength,Action<string> log)
        {
            if(items.Count==0||body.deltas==null)return;
            var moving=Enumerable.Range(0,body.vertices.Length).Where(i=>body.deltas[i].sqrMagnitude>1e-8f).ToArray();
            if(moving.Length==0)return;
            var b=new Bounds(body.vertices[moving[0]],Vector3.zero);
            foreach(int i in moving)b.Encapsulate(body.vertices[i]);
            b.Expand(new Vector3(1,2,2));int count=0;
            var shaped=new Surface(body.vertices.Select((v,i)=>v+body.deltas[i]*strength).ToArray(),body.triangles);
            foreach(var item in items)
            {
                var p=item.original;var q=item.result;var tris=item.renderer.sharedMesh.triangles;
                Func<int,bool> eligible=i=>p[i].z>=b.min.z&&p[i].z<=b.max.z&&p[i].x>=b.min.x&&p[i].x<=b.max.x&&p[i].y<=b.max.y;
                foreach(var ids in Groups(p,tris,i=>p[i].y<=b.max.y))
                {
                    if(!ids.Any(eligible))continue;
                    if(Fit(p,q,ids,shaped)){count++;continue;}
                    // A bikini cup and its horizontal string may be one connected mesh.
                    // Restrict the fallback to a narrow, bilateral centre span, not vertical ties.
                    var middle=ids.Where(i=>Mathf.Abs(p[i].x)<2.5f).ToArray();
                    if(middle.Length<12||middle.Min(i=>p[i].x)>-1.5f||middle.Max(i=>p[i].x)<1.5f)continue;
                    var set=new HashSet<int>(middle);
                    foreach(var span in Groups(p,tris,i=>set.Contains(i)))
                    {
                        if(span.Min(i=>p[i].x)>-1.5f||span.Max(i=>p[i].x)<1.5f)continue;
                        if(Fit(p,q,span,shaped))count++;
                    }
                }
            }
            log("細帯の張り保持: "+count+"区間");
        }
        static IEnumerable<int[]> Groups(Vector3[] p,int[] tris,Func<int,bool> include)
        {
            var parent=new int[p.Length];for(int i=0;i<p.Length;i++)parent[i]=include(i)?i:-1;
            Func<int,int> find=null;find=i=>parent[i]==i?i:(parent[i]=find(parent[i]));
            Action<int,int> join=(a,b)=>{if(parent[a]<0||parent[b]<0)return;a=find(a);b=find(b);if(a!=b)parent[b]=a;};
            for(int t=0;t<tris.Length;t+=3){join(tris[t],tris[t+1]);join(tris[t+1],tris[t+2]);join(tris[t+2],tris[t]);}
            var weld=new Dictionary<Vector3Int,int>();
            for(int i=0;i<p.Length;i++)if(parent[i]>=0){var key=Vector3Int.RoundToInt(p[i]*10000);int j;if(weld.TryGetValue(key,out j))join(i,j);else weld[key]=i;}
            return Enumerable.Range(0,p.Length).Where(i=>parent[i]>=0).GroupBy(find).Select(g=>g.ToArray()).Where(g=>g.Length>=12).ToArray();
        }
        internal static bool Fit(Vector3[] p,Vector3[] q,int[] ids,Surface shaped=null)
        {
            if(ids.Length<12||!ids.Any(i=>(q[i]-p[i]).sqrMagnitude>1e-8f))return false;
            Vector2 center=Vector2.zero;foreach(int i in ids)center+=new Vector2(p[i].x,p[i].z);center/=ids.Length;
            float xx=0,xz=0,zz=0;foreach(int i in ids){var v=new Vector2(p[i].x,p[i].z)-center;xx+=v.x*v.x;xz+=v.x*v.y;zz+=v.y*v.y;}
            var axis=xx>=zz?Vector2.right:Vector2.up;
            for(int pass=0;pass<12;pass++)axis=new Vector2(xx*axis.x+xz*axis.y,xz*axis.x+zz*axis.y).normalized;
            var side=new Vector2(-axis.y,axis.x);
            Func<int,float> along=i=>Vector2.Dot(new Vector2(p[i].x,p[i].z)-center,axis);
            Func<int,float> across=i=>Vector2.Dot(new Vector2(p[i].x,p[i].z)-center,side);
            float min=ids.Min(along),max=ids.Max(along),length=max-min,width=ids.Max(across)-ids.Min(across);
            if(length<3||width>1.6f||length<4*width)return false;
            var start=ids.Where(i=>along(i)<min+length*.08f).ToArray();var end=ids.Where(i=>along(i)>max-length*.08f).ToArray();
            if(start.Length==0||end.Length==0)return false;
            var da=start.Aggregate(Vector3.zero,(s,i)=>s+q[i]-p[i])/start.Length;
            var db=end.Aggregate(Vector3.zero,(s,i)=>s+q[i]-p[i])/end.Length;
            int bins=Mathf.Clamp(Mathf.CeilToInt(length/.4f),12,64);
            var now=new float[bins];var number=new int[bins];
            foreach(int i in ids){int k=Mathf.Clamp(Mathf.RoundToInt((along(i)-min)/length*(bins-1)),0,bins-1);now[k]+=q[i].y;number[k]++;}
            for(int k=0;k<bins;k++)if(number[k]>0){now[k]/=number[k];}
            for(int k=0;k<bins;k++)if(number[k]==0)
            {
                int a=k-1,c=k+1;while(a>=0&&number[a]==0)a--;while(c<bins&&number[c]==0)c++;
                if(a<0||c>=bins||c-a>bins*.35f)return false;
                now[k]=Mathf.Lerp(now[a],now[c],(k-a)/(float)(c-a));
            }
            var support=(float[])now.Clone();
            // A fixed forward-ray pass protects the new XZ span without iterative collisions.
            if(shaped!=null)foreach(int i in ids){float s=Mathf.Clamp01((along(i)-min)/length);var d=Vector3.Lerp(da,db,s);var hit=shaped.Front(p[i].x+d.x,p[i].z+d.z);if(!hit.HasValue)continue;float at=s*(bins-1);int a=Mathf.FloorToInt(at),c=Mathf.Min(a+1,bins-1);float need=Mathf.Max(0,q[i].y-hit.Value.y+.06f);support[a]=Mathf.Min(support[a],now[a]-need);support[c]=Mathf.Min(support[c],now[c]-need);}
            var newHull=Envelope(support);var lift=new float[bins];
            for(int k=0;k<bins;k++)lift[k]=Mathf.Clamp(now[k]-newHull[k],0,3);
            foreach(int i in ids)
            {
                float s=Mathf.Clamp01((along(i)-min)/length);var delta=Vector3.Lerp(da,db,s);
                float t=Mathf.Min(s*(bins-1),bins-1.001f);int k=(int)t;
                // Keep authored XZ curvature; interpolate only the new endpoint displacement.
                q[i]=new Vector3(p[i].x+delta.x,q[i].y-Mathf.Lerp(lift[k],lift[k+1],t-k),p[i].z+delta.z);
            }
            return true;
        }
        static float[] Envelope(float[] values)
        {
            var hull=new List<int>();
            for(int c=0;c<values.Length;c++)
            {while(hull.Count>=2){int a=hull[hull.Count-2],b=hull[hull.Count-1];if((b-a)*(values[c]-values[b])-(values[b]-values[a])*(c-b)>0)break;hull.RemoveAt(hull.Count-1);}hull.Add(c);}
            var result=new float[values.Length];
            for(int k=1;k<hull.Count;k++){int a=hull[k-1],b=hull[k];for(int i=a;i<=b;i++)result[i]=Mathf.Lerp(values[a],values[b],(i-a)/(float)(b-a));}
            return result;
        }
    }
}

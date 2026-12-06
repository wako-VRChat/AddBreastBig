using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEditor;

namespace Wakorie.AddBreastBig
{
    // Solve only violated, authored layer contacts. All measurements are in reference centimetres.
    internal static class FinalFit
    {
        sealed class Support { internal LayerFit.Part part; internal Surface rest, moved; }
        sealed class Contact
        {
            internal LayerFit.Item item;
            internal int a,b,c,support;
            internal Vector3 weights,normal,anchorWeights;
            internal int sa,sb,sc;
            internal float sign, clearance;
        }
        // Speed-first defaults: sample faces sparsely and accept 0.3 mm contact error.
        const float ContactTolerance=.03f;
        const int MaxIterations=12;
        static readonly Vector3[] FastSamples={Vector3.right,Vector3.up,Vector3.forward,new Vector3(1f/3,1f/3,1f/3)};
        static readonly Vector3[] Samples={Vector3.right,Vector3.up,Vector3.forward,
            new Vector3(.5f,.5f,0),new Vector3(.5f,0,.5f),new Vector3(0,.5f,.5f),new Vector3(1f/3,1f/3,1f/3)};
        static Vector3 Point(Vector3[] p,Contact c)=>p[c.a]*c.weights.x+p[c.b]*c.weights.y+p[c.c]*c.weights.z;

        // Coincident seams, opposite thickness sheets, and small fittings share a correction.
        internal static int[][] Units(LayerFit.Item item,List<LayerFit.Part> parts)
        {
            var p=item.original;var t=item.renderer.sharedMesh.triangles;var normals=new Vector3[p.Length];
            for(int k=0;k<t.Length;k+=3){var n=Vector3.Cross(p[t[k+1]]-p[t[k]],p[t[k+2]]-p[t[k]]);for(int j=0;j<3;j++)normals[t[k+j]]+=n;}
            for(int i=0;i<p.Length;i++)normals[i].Normalize();
            var parent=Enumerable.Range(0,p.Length).ToArray();
            Func<int,int> find=null;find=i=>parent[i]==i?i:(parent[i]=find(parent[i]));
            Action<int,int> join=(a,b)=>{a=find(a);b=find(b);if(a!=b)parent[b]=a;};
            const float radius=.4f;var grid=new Dictionary<Vector3Int,List<int>>();
            for(int i=0;i<p.Length;i++){var key=Vector3Int.FloorToInt(p[i]/radius);if(!grid.ContainsKey(key))grid[key]=new List<int>();grid[key].Add(i);}
            var match=Enumerable.Repeat(-1,p.Length).ToArray();
            for(int i=0;i<p.Length;i++){
                var key=Vector3Int.FloorToInt(p[i]/radius);float best=radius*radius;
                for(int x=-1;x<=1;x++)for(int y=-1;y<=1;y++)for(int z=-1;z<=1;z++){
                    List<int> ids;if(!grid.TryGetValue(key+new Vector3Int(x,y,z),out ids))continue;
                    foreach(int j in ids){if(i==j)continue;var offset=p[j]-p[i];float d=offset.sqrMagnitude;
                        if(d<1e-8f){join(i,j);continue;}
                        if(d>=best||Vector3.Dot(normals[i],normals[j])>-.65f||Mathf.Abs(Vector3.Dot(offset.normalized,normals[i]))<.72f)continue;
                        best=d;match[i]=j;
                    }
                }
            }
            for(int i=0;i<p.Length;i++)if(match[i]>=0&&match[match[i]]==i)join(i,match[i]);
            foreach(var ids in CompactFit.Groups(p,parts.Where(v=>v.item==item).Select(v=>v.ids)))foreach(int i in ids)join(ids[0],i);
            return Enumerable.Range(0,p.Length).GroupBy(find).Select(g=>g.ToArray()).ToArray();
        }

        internal static void Resolve(List<LayerFit.Item> items,Surface body,float strength,Action<string> log,bool auditOnly=false,Profile profile=null)
        {
            if(items.Count==0)return;
            var timer=System.Diagnostics.Stopwatch.StartNew();
            var parts=LayerFit.Parts(items,profile??new Profile());
            var supports=parts.Select(p=>new Support{part=p,rest=p.original}).ToList();
            supports.Add(new Support{rest=body,moved=new Surface(body.vertices.Select((p,i)=>p+body.deltas[i]*strength).ToArray(),body.triangles)});
            int bodyIndex=supports.Count-1;
            var contacts=new List<Contact>();
            // Small fittings must not lose their contact budget behind a dense cloth panel.
            foreach(var part in parts.OrderBy(p=>p.bounds.size.magnitude)){var item=part.item;var p=item.original;var q=item.result;
                var sampled=new HashSet<int>();
                for(int k=0;k<part.tris.Length;k+=3){if(!auditOnly&&timer.Elapsed.TotalSeconds>8)break;int a=part.tris[k],b=part.tris[k+1],c=part.tris[k+2];
                    // Include stationary neighbours: contact correction may move them later.
                    foreach(var w in (auditOnly?Samples:FastSamples)){if(!auditOnly&&(w.x==1||w.y==1||w.z==1)&&!sampled.Add(w.x==1?a:w.y==1?b:c))continue;var point=p[a]*w.x+p[b]*w.y+p[c]*w.z;var bodyHit=body.Nearest(point);
                        for(int j=0;j<supports.Count;j++){
                            var support=supports[j];if(support.part==part)continue;
                            if(j!=bodyIndex&&(support.part.bounds.size.magnitude<3||support.part.bounds.SqrDistance(point)>1))continue;
                            var hit=j==bodyIndex?bodyHit:support.rest.Nearest(point);var offset=point-hit.point;
                            float signed=Vector3.Dot(offset,hit.normal);float sign=signed>=0?1:-1;
                            if(j==bodyIndex){if(signed<-.02f||hit.distance>1.5f)continue;sign=1;}
                            else if(hit.distance<.025f||hit.distance>1||Vector3.Dot(offset.normalized,bodyHit.normal)<.45f||Mathf.Abs(signed)<hit.distance*.65f)continue;
                            var st=support.rest.triangles;int ti=hit.triangle*3;
                            contacts.Add(new Contact{item=item,a=a,b=b,c=c,weights=w,support=j,sign=sign,normal=hit.normal*sign,sa=st[ti],sb=st[ti+1],sc=st[ti+2],anchorWeights=hit.bary,clearance=auditOnly?0:(j==bodyIndex?0:(part.bounds.size.magnitude<6?.08f:.04f))*Mathf.Min(1,strength)});
                        }
                    }
                }
            }
            var units=items.ToDictionary(i=>i,i=>Units(i,parts));
            var groupIndex=items.ToDictionary(i=>i,i=>new int[i.original.Length]);
            var groups=new List<(LayerFit.Item item,int[] vertices)>();
            foreach(var item in items)foreach(var group in units[item]){int g=groups.Count;groups.Add((item,group));foreach(int v in group)groupIndex[item][v]=g;}
            var rows=new List<Dictionary<int,float>>();var activeContacts=new List<Contact>();var initialGap=new List<float>();
            foreach(var c in contacts){var coeff=new Dictionary<int,float>();Action<LayerFit.Item,int,float> add=(item,vertex,weight)=>{int g=groupIndex[item][vertex];if(!coeff.ContainsKey(g))coeff[g]=0;coeff[g]+=weight;};
                add(c.item,c.a,c.weights.x);add(c.item,c.b,c.weights.y);add(c.item,c.c,c.weights.z);
                var support=supports[c.support];var v=support.part==null?support.moved.vertices:support.part.item.result;
                if(support.part!=null){add(support.part.item,c.sa,-c.anchorWeights.x);add(support.part.item,c.sb,-c.anchorWeights.y);add(support.part.item,c.sc,-c.anchorWeights.z);}
                coeff=coeff.Where(k=>Mathf.Abs(k.Value)>1e-5f).ToDictionary(k=>k.Key,k=>k.Value);if(coeff.Count==0||coeff.Sum(k=>Mathf.Abs(k.Value))<.1f)continue;
                var anchor=v[c.sa]*c.anchorWeights.x+v[c.sb]*c.anchorWeights.y+v[c.sc]*c.anchorWeights.z;
                initialGap.Add(Vector3.Dot(Point(c.item.result,c)-anchor,c.normal));rows.Add(coeff);activeContacts.Add(c);
            }
            var indices=rows.Select(r=>r.Keys.ToArray()).ToArray();var coefficients=rows.Select(r=>r.Values.ToArray()).ToArray();var rowNorms=coefficients.Select(r=>r.Sum(v=>Mathf.Abs(v))).ToArray();
            contacts=activeContacts;var targets=contacts.Select(c=>c.clearance).ToArray();var offsets=new Vector3[groups.Count];
            Func<int,Vector3[],float> needFor=(k,offset)=>{var d=Vector3.zero;for(int j=0;j<indices[k].Length;j++)d+=offset[indices[k][j]]*coefficients[k][j];return targets[k]-initialGap[k]-Vector3.Dot(d,contacts[k].normal);};
            Func<Vector3[],float> energy=offset=>{float sum=0;for(int k=0;k<contacts.Count;k++){float n=Mathf.Max(0,needFor(k,offset)-ContactTolerance);sum+=n*n;}return sum;};
            int initial=Enumerable.Range(0,contacts.Count).Count(k=>needFor(k,offsets)>.005f);float score=energy(offsets);int passes=0;
            if(!auditOnly){
            for(int iteration=0;iteration<MaxIterations&&score>1e-6f&&timer.Elapsed.TotalSeconds<12;iteration++,passes++){
                if(iteration%10==0&&EditorUtility.DisplayCancelableProgressBar("Add_BreastBig","布の最終接触補正 "+passes,iteration/(float)MaxIterations))throw new OperationCanceledException();
                var gradient=new Vector3[groups.Count];var diagonal=new float[groups.Count];
                for(int k=0;k<contacts.Count;k++){float need=needFor(k,offsets)-ContactTolerance;if(need<=0)continue;float sum=rowNorms[k];
                    for(int j=0;j<indices[k].Length;j++){int g=indices[k][j];float weight=coefficients[k][j];gradient[g]+=contacts[k].normal*(need*weight);diagonal[g]+=Mathf.Abs(weight)*sum;}
                }
                var step=new Vector3[groups.Count];for(int g=0;g<step.Length;g++)if(diagonal[g]>0)step[g]=Vector3.ClampMagnitude(gradient[g]/diagonal[g],.04f);
                bool accepted=false;var proposed=new Vector3[offsets.Length];
                for(float scale=4;scale>=.015625f;scale*=.5f){for(int g=0;g<offsets.Length;g++)proposed[g]=offsets[g]+step[g]*scale;float next=energy(proposed);if(next<score){score=next;accepted=true;break;}}
                if(!accepted)break;offsets=proposed;
            }
            }
            for(int g=0;g<groups.Count;g++)foreach(int v in groups[g].vertices)groups[g].item.result[v]+=offsets[g];
            if(!auditOnly){log("速度優先の接触補正: "+timer.Elapsed.TotalSeconds.ToString("F2")+"秒 / 拘束="+contacts.Count+" / 反復="+passes+"（0.3mm以下は追い込まない・全辺検査省略）");return;}
            foreach(var support in supports)if(support.part!=null)support.moved=new Surface(support.part.item.result,support.part.tris);
            int penetrating=0;float penetration=0;
            foreach(var c in contacts){var point=Point(c.item.result,c);var support=supports[c.support];var hit=support.moved.Nearest(point);int t=hit.triangle*3;var rest=support.rest;var ra=rest.vertices[rest.triangles[t]];var rb=rest.vertices[rest.triangles[t+1]];var rc=rest.vertices[rest.triangles[t+2]];var restNormal=Vector3.Cross(rb-ra,rc-ra).normalized;float oldSide=Vector3.Dot(Point(c.item.original,c)-ra,restNormal);if(Mathf.Abs(oldSide)<.005f)continue;float signed=Vector3.Dot(point-hit.point,hit.normal)*(oldSide>0?1:-1);
                // Outside a triangle's footprint its supporting plane is not a cloth collision.
                if(Mathf.Min(hit.bary.x,Mathf.Min(hit.bary.y,hit.bary.z))<.0001f)continue;
                if(signed<-.005f){penetrating++;penetration=Mathf.Max(penetration,-signed);if(auditOnly&&penetrating<=15)log("Actual "+c.item.renderer.name+" p="+Point(c.item.original,c)+" q="+point+" oldSide="+oldSide+" signed="+signed+" bary="+hit.bary);}
            }
            int newCrossings=0;
            var movedBounds=parts.Select(p=>{var bounds=new Bounds(p.item.result[p.ids[0]],Vector3.zero);foreach(int i in p.ids)bounds.Encapsulate(p.item.result[i]);return bounds;}).ToArray();
            for(int a=0;a<parts.Count;a++)for(int b=0;b<parts.Count;b++){
                if(a==b||!movedBounds[a].Intersects(movedBounds[b]))continue;var outer=parts[a];var target=supports[b];var seen=new HashSet<ulong>();
                for(int t=0;t<outer.tris.Length;t+=3)for(int e=0;e<3;e++){int i=outer.tris[t+e],j=outer.tris[t+(e+1)%3];ulong key=((ulong)Math.Min(i,j)<<32)|(uint)Math.Max(i,j);if(!seen.Add(key))continue;
                    if(!target.moved.IntersectsSegment(outer.item.result[i],outer.item.result[j])||target.rest.IntersectsSegment(outer.item.original[i],outer.item.original[j]))continue;
                    newCrossings++;if(auditOnly&&newCrossings<=10)log("New crossing "+outer.item.renderer.name+" -> "+parts[b].item.renderer.name+" rest="+outer.item.original[i]+"/"+outer.item.original[j]);
                }
            }
            log("交差差分検査: 変形前とは交差する辺が異なる箇所="+newCrossings+" / 参考・面の側変化="+penetrating);
            // Sewn/interlocked parts already intersect at rest; EdgeFit separately checks originally disjoint parts.
            Func<int,float> marginNeed=k=>needFor(k,offsets)+contacts[k].clearance-targets[k];
            int remaining=Enumerable.Range(0,contacts.Count).Count(k=>marginNeed(k)>.005f);float worst=contacts.Count==0?0:Enumerable.Range(0,contacts.Count).Max(marginNeed);
            log("最終接触検査: 拘束="+contacts.Count+" 違反="+initial+" → "+remaining+" 最大不足cm="+worst+" 誤差="+score+" 反復="+passes);
            foreach(var g in Enumerable.Range(0,contacts.Count).Where(k=>marginNeed(k)>.005f).GroupBy(k=>contacts[k].item.renderer.name+" ← "+(supports[contacts[k].support].part==null?"Body":supports[contacts[k].support].part.item.renderer.name)))log("接触残件 "+g.Key+": "+g.Count()+" max="+g.Max(marginNeed));
        }
    }
}

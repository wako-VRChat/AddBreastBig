using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEditor;

namespace Wakorie.AddBreastBig
{
    // Recheck actual deformed surfaces after strip reconstruction. Reference units are cm.
    internal static class ContactPolish
    {
        sealed class Support { internal LayerFit.Part part; internal Surface rest,moved; internal bool fixedMesh; }
        sealed class Probe { internal LayerFit.Item item; internal int a,b,c; internal Vector3 weights; }
        sealed class Contact { internal Probe probe; internal int support; internal float sign,target; }
        static Vector3 At(Vector3[] p,Probe s)=>p[s.a]*s.weights.x+p[s.b]*s.weights.y+p[s.c]*s.weights.z;
        static readonly Vector3[] Samples={Vector3.right,Vector3.up,Vector3.forward,
            new Vector3(.5f,.5f,0),new Vector3(0,.5f,.5f),new Vector3(.5f,0,.5f),Vector3.one/3};

        // Repair locally reversed cloth triangles with an area constraint, keeping correction units intact.
        internal static int RepairFolds(List<LayerFit.Item> items,List<(LayerFit.Item item,int[] ids)> groups,Dictionary<LayerFit.Item,int[]> map,Action<string> log,Surface body=null)
        {
            var watch=System.Diagnostics.Stopwatch.StartNew();
            Bounds region=default(Bounds);bool restricted=false;
            if(body!=null&&body.deltas!=null){for(int i=0;i<body.vertices.Length;i++)if(body.deltas[i].sqrMagnitude>1e-8f){if(!restricted){region=new Bounds(body.vertices[i],Vector3.zero);restricted=true;}else region.Encapsulate(body.vertices[i]);}if(restricted)region.Expand(4);}
            var faces=new List<(LayerFit.Item item,int a,int b,int c,Vector3 n,float area)>();
            foreach(var item in items){var p=item.original;var q=item.result;var t=item.renderer.sharedMesh.triangles;
                for(int k=0;k<t.Length;k+=3){int a=t[k],b=t[k+1],c=t[k+2];var center=(p[a]+p[b]+p[c])/3;
                    if(center.y>0||(restricted&&!region.Contains(center)))continue;
                    if((q[a]-p[a]).sqrMagnitude+(q[b]-p[b]).sqrMagnitude+(q[c]-p[c]).sqrMagnitude<1e-8f)continue;
                    var n=Vector3.Cross(p[b]-p[a],p[c]-p[a]);float area=n.magnitude;if(area<1e-7f||Mathf.Abs(n.y)/area<.3f)continue;
                    faces.Add((item,a,b,c,n/area,area));}}
            Func<(float score,int count)> measure=()=>{float score=0;int count=0;foreach(var f in faces){var q=f.item.result;float ratio=Vector3.Dot(Vector3.Cross(q[f.b]-q[f.a],q[f.c]-q[f.a]),f.n)/f.area;float e=Mathf.Max(0,.04f-ratio);score+=e*e;if(ratio<=0)count++;}return(score,count);};
            var state=measure();int initial=state.count;if(initial==0)return 0;
            for(int pass=0;pass<8&&state.score>1e-6f&&watch.Elapsed.TotalSeconds<1.5;pass++){
                var delta=new Vector3[groups.Count];var counts=new int[groups.Count];
                foreach(var f in faces){var q=f.item.result;float area=Vector3.Dot(Vector3.Cross(q[f.b]-q[f.a],q[f.c]-q[f.a]),f.n);float need=f.area*.06f-area;if(need<=0)continue;
                    var grads=new[]{Vector3.Cross(q[f.b]-q[f.c],f.n),Vector3.Cross(q[f.c]-q[f.a],f.n),Vector3.Cross(q[f.a]-q[f.b],f.n)};int[] ids={f.a,f.b,f.c};var row=new Dictionary<int,Vector3>();for(int j=0;j<3;j++){int g=map[f.item][ids[j]];if(!row.ContainsKey(g))row[g]=Vector3.zero;row[g]+=grads[j];}float denom=row.Sum(x=>x.Value.sqrMagnitude);if(denom<1e-10f)continue;
                    foreach(var pair in row){delta[pair.Key]+=pair.Value*(need/denom);counts[pair.Key]++;}}
                for(int g=0;g<delta.Length;g++)if(counts[g]>0)delta[g]=Vector3.ClampMagnitude(delta[g]/counts[g],.12f);
                var before=items.ToDictionary(i=>i,i=>(Vector3[])i.result.Clone());bool accepted=false;
                foreach(float scale in new[]{1f,.5f,.25f}){foreach(var item in items)Array.Copy(before[item],item.result,item.result.Length);for(int g=0;g<groups.Count;g++)foreach(int i in groups[g].ids)groups[g].item.result[i]+=delta[g]*scale;var next=measure();if(next.score<state.score&&next.count<=state.count){state=next;accepted=true;break;}}
                if(!accepted){foreach(var item in items)Array.Copy(before[item],item.result,item.result.Length);break;}
            }
            log("局所的な面反転: "+initial+"→"+state.count+" / "+watch.Elapsed.TotalSeconds.ToString("F2")+"秒");return state.count;
        }

        internal static List<LayerFit.Item> External(Transform frame,GameObject clothing,SkinnedMeshRenderer body,float strength)
        {
            var result=new List<LayerFit.Item>();
            for(var t=clothing.transform;t&&t!=frame;t=t.parent)if(!t.gameObject.activeSelf)return result;
            foreach(var r in frame.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if(!r.enabled||!r.sharedMesh||r==body||r.transform.IsChildOf(clothing.transform))continue;
                bool visible=true;for(var t=r.transform;t&&t!=frame;t=t.parent)if(!t.gameObject.activeSelf||t.CompareTag("EditorOnly")){visible=false;break;}
                int shape=r.sharedMesh.GetBlendShapeIndex("breast_big");if(!visible||shape<0)continue;
                var space=new SkinSpace(r,frame);var d=new Vector3[r.sharedMesh.vertexCount];
                r.sharedMesh.GetBlendShapeFrameVertices(shape,r.sharedMesh.GetBlendShapeFrameCount(shape)-1,d,null,null);
                var moved=space.vertices.Select((v,i)=>v+Data.ToReference(space.matrices[i].MultiplyVector(d[i]))*strength).ToArray();
                result.Add(new LayerFit.Item{renderer=r,space=space,original=space.vertices,result=moved});
            }
            return result;
        }

        internal static void Resolve(List<LayerFit.Item> items,Surface body,float strength,Action<string> log,double budget=18,List<LayerFit.Item> external=null,Profile profile=null)
        {
            if(items.Count==0||budget<.5)return;
            var watch=System.Diagnostics.Stopwatch.StartNew();
            if(profile==null)profile=new Profile();
            var parts=LayerFit.Parts(items,profile);
            var supports=parts.Select(p=>new Support{part=p,rest=p.original}).ToList();
            if(external!=null)supports.AddRange(LayerFit.Parts(external,profile).Select(p=>new Support{part=p,rest=p.original,fixedMesh=true}));
            foreach(var s in supports)s.moved=new Surface(s.part.item.result,s.part.tris);
            int bodyIndex=supports.Count;
            supports.Add(new Support{rest=body,moved=new Surface(body.vertices.Select((v,i)=>v+body.deltas[i]*strength).ToArray(),body.triangles),fixedMesh=true});
            var groups=new List<(LayerFit.Item item,int[] ids)>();var map=items.ToDictionary(i=>i,i=>new int[i.original.Length]);
            foreach(var item in items)foreach(var ids in FinalFit.Units(item,parts)){int g=groups.Count;groups.Add((item,ids));foreach(int i in ids)map[item][i]=g;}
            RepairFolds(items,groups,map,log,body);foreach(var s in supports)if(!s.fixedMesh)s.moved=new Surface(s.part.item.result,s.part.tris);
            var neighbours=Enumerable.Range(0,groups.Count).Select(i=>new HashSet<int>()).ToArray();
            foreach(var item in items){var t=item.renderer.sharedMesh.triangles;for(int k=0;k<t.Length;k+=3)for(int j=0;j<3;j++){int a=map[item][t[k+j]],b=map[item][t[k+(j+1)%3]];if(a!=b){neighbours[a].Add(b);neighbours[b].Add(a);}}}
            var contacts=new List<Contact>();int probes=0;
            foreach(var part in parts.OrderBy(p=>p.bounds.size.magnitude))
            {
                if(watch.Elapsed.TotalSeconds>budget*.55||probes>=16000)break;
                var size=part.bounds.size;bool hanging=size.z>6&&size.x<2.5f&&size.z>size.x*4;
                var seen=new HashSet<int>();int stride=Math.Max(1,part.tris.Length/3/1400);
                for(int k=0;k<part.tris.Length;k+=3*stride)
                {
                    if((k/3)%32==0&&(watch.Elapsed.TotalSeconds>budget*.55||probes>=16000))break;
                    int a=part.tris[k],b=part.tris[k+1],c=part.tris[k+2];
                    foreach(var w in Samples)
                    {
                        if((w.x==1||w.y==1||w.z==1)&&!seen.Add(w.x==1?a:w.y==1?b:c))continue;
                        var probe=new Probe{item=part.item,a=a,b=b,c=c,weights=w};var p=At(part.item.original,probe);var q=At(part.item.result,probe);
                        var bh=body.Nearest(p);if(bh.distance>3||((p-q).sqrMagnitude<1e-9f&&bh.delta.sqrMagnitude*strength*strength<1e-9f))continue;probes++;
                        if(bh.distance<1.6f)contacts.Add(new Contact{probe=probe,support=bodyIndex,sign=1,target=bh.Signed(p)>=-.15f?Mathf.Lerp(Mathf.Min(0,bh.Signed(p)),.035f,Mathf.Clamp01(strength)):bh.Signed(p)});
                        // Long narrow hanging strips already have a coherent drape solution.
                        // Keep body clearance but do not introduce pointwise cloth pushes that kink the strip.
                        if(hanging)continue;
                        for(int s=0;s<bodyIndex;s++)
                        {
                            var support=supports[s];if(support.part==part||support.part.bounds.SqrDistance(p)>1.44f)continue;
                            var h=support.rest.Nearest(p);var offset=p-h.point;float d=Vector3.Dot(offset,h.normal);
                            // Only authored outer layers. Stitches and original intersections are not pushed apart.
                            if(h.distance<.025f||h.distance>1.2f||Mathf.Abs(d)<h.distance*.65f||Vector3.Dot(offset.normalized,bh.normal)<.45f)continue;
                            contacts.Add(new Contact{probe=probe,support=s,sign=Mathf.Sign(d),target=Mathf.Min(.04f,Mathf.Abs(d)*.5f)});
                        }
                    }
                }
            }
            Action rebuild=()=>{foreach(var s in supports)if(!s.fixedMesh)s.moved=new Surface(s.part.item.result,s.part.tris);};
            Func<Contact,(float need,Vector3 normal)> residual=c=>{
                var q=At(c.probe.item.result,c.probe);var h=supports[c.support].moved.Nearest(q);
                // A nearest edge outside the face footprint is not evidence of crossing a cloth sheet.
                float sign=c.sign;
                if(c.support!=bodyIndex){
                    var offset=q-h.point;
                    if(Mathf.Min(h.bary.x,Mathf.Min(h.bary.y,h.bary.z))<.00001f&&Mathf.Abs(Vector3.Dot(offset,h.normal))<h.distance*.8f)return (0,Vector3.zero);
                    // The closest face can change to the reverse thickness sheet after deformation.
                    var rest=supports[c.support].rest;int k=h.triangle*3;var a=rest.vertices[rest.triangles[k]];var b=rest.vertices[rest.triangles[k+1]];var d=rest.vertices[rest.triangles[k+2]];
                    float authoredSide=Vector3.Dot(At(c.probe.item.original,c.probe)-(a*h.bary.x+b*h.bary.y+d*h.bary.z),Vector3.Cross(b-a,d-a).normalized);
                    if(Mathf.Abs(authoredSide)<.005f)return (0,Vector3.zero);sign=Mathf.Sign(authoredSide);
                }
                float need=Mathf.Max(0,c.target-h.Signed(q)*sign-.01f);
                // Large remaining cloth conflicts may be sewn overlaps or ambiguous layer relationships.
                // Only polish small, well-localized inter-object contacts instead of forcing a new silhouette.
                return (need,h.normal*sign);
            };
            // Freeze the minor-contact set before solving; do not drop a growing error during line search.
            int largeConflicts=contacts.Count(c=>c.support!=bodyIndex&&residual(c).need>.3f);
            contacts=contacts.Where(c=>c.support==bodyIndex||residual(c).need<=.3f).ToList();
            Func<(double score,float worst,int count)> measure=()=>{double score=0;float worst=0;int count=0;foreach(var c in contacts){float n=residual(c).need;if(n>.005f){count++;worst=Mathf.Max(worst,n);score+=n*n;}}return(score,worst,count);};
            var initial=measure();var state=initial;int accepted=0;
            for(int pass=0;pass<6&&state.count>0&&watch.Elapsed.TotalSeconds<budget;pass++)
            {
                if(EditorUtility.DisplayCancelableProgressBar("Add_BreastBig","変形後の実接触を補正 "+(pass+1),pass/6f))throw new OperationCanceledException();
                var delta=new Vector3[groups.Count];var count=new int[groups.Count];var peak=new float[groups.Count];
                foreach(var c in contacts)
                {
                    var r=residual(c);if(r.need<=.005f)continue;var p=c.probe;
                    int[] ids={p.a,p.b,p.c};float[] w={p.weights.x,p.weights.y,p.weights.z};
                    for(int j=0;j<3;j++)if(w[j]>0){int g=map[p.item][ids[j]];delta[g]+=r.normal*r.need*w[j];count[g]++;peak[g]=Mathf.Max(peak[g],r.need);}
                }
                for(int g=0;g<delta.Length;g++)if(count[g]>0)delta[g]=delta[g].normalized*Mathf.Min(.35f,peak[g]);
                // Spread the correction into adjacent cloth instead of creating an isolated spike.
                for(int passSmooth=0;passSmooth<2;passSmooth++){var next=(Vector3[])delta.Clone();for(int g=0;g<delta.Length;g++){var sum=Vector3.zero;foreach(int n in neighbours[g])sum+=delta[n];if(neighbours[g].Count>0){var avg=sum/neighbours[g].Count;if(avg.magnitude>delta[g].magnitude)next[g]=Vector3.Lerp(delta[g],avg,.65f);}}delta=next;}
                var before=items.ToDictionary(i=>i,i=>(Vector3[])i.result.Clone());bool improved=false;
                foreach(float scale in new[]{1f,.5f})
                {
                    foreach(var item in items)Array.Copy(before[item],item.result,item.result.Length);
                    for(int g=0;g<groups.Count;g++)foreach(int i in groups[g].ids)groups[g].item.result[i]+=delta[g]*scale;
                    rebuild();var after=measure();
                    if(after.score<state.score*.999&&after.worst<=state.worst+.02f){state=after;improved=true;accepted++;break;}
                    if(watch.Elapsed.TotalSeconds>=budget)break;
                }
                if(!improved){foreach(var item in items)Array.Copy(before[item],item.result,item.result.Length);rebuild();break;}
            }
            log("実接触仕上げ: "+watch.Elapsed.TotalSeconds.ToString("F2")+"秒 / 検査="+contacts.Count+" / 違反="+initial.count+"→"+state.count+" / 最大不足cm="+initial.worst.ToString("F3")+"→"+state.worst.ToString("F3")+" / 採用反復="+accepted+" / 大きな布干渉の保留="+largeConflicts+" / 外部衣装="+(external==null?0:external.Count));
        }
    }
}

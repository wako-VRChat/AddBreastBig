using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;

namespace Wakorie.AddBreastBig
{
    internal sealed class Deformer
    {
        readonly Profile profile;
        readonly Surface body,shaped;
        readonly float strength;
        readonly Dictionary<int,Vector3?> fronts=new Dictionary<int,Vector3?>();
        readonly Dictionary<int,Vector3?> fittedCenters=new Dictionary<int,Vector3?>(),freeCenters=new Dictionary<int,Vector3?>();
        internal int affected,remaining;
        internal Deformer(Profile profile,float strength,Surface actualBody=null)
        {
            this.profile=profile;this.strength=strength;body=actualBody??profile.Body;
            shaped=new Surface(body.vertices.Select((p,i)=>p+body.deltas[i]*strength).ToArray(),body.triangles);
        }
        internal static float Smooth(float a,float b,float x){float t=Mathf.Clamp01((x-a)/(b-a));return t*t*(3-2*t);}
        internal Vector3 Sample(Vector3 p,float hanging,out float influence)
        {
            Vector3 sum=Vector3.zero;float weight=0,minimum=float.PositiveInfinity,fitted=minimum;
            foreach(var pair in profile.fields)
            {
                if(pair.Key=="body")continue;
                var h=pair.Value.Nearest(p);bool hang=pair.Key=="silhouette"||pair.Key=="curtain";
                minimum=Mathf.Min(minimum,h.distance);if(!hang)fitted=Mathf.Min(fitted,h.distance);
                float w=(hang?hanging:1)/Mathf.Pow(.35f+h.distance,2);sum+=h.delta*w;weight+=w;
            }
            minimum=Mathf.Lerp(fitted,minimum,hanging);
            influence=minimum>=5?0:minimum<=.75f?1:Smooth(0,1,(5-minimum)/4.25f);
            return weight>0?sum/weight:Vector3.zero;
        }
        Vector3? Front(int i){if(!fronts.ContainsKey(i))fronts[i]=body.Front(i*1.25f);return fronts[i];}
        float CenterWeight(Vector3 p,float gap)
        {
            if(Mathf.Abs(p.x)>=1.45f)return 0;float z=p.z/1.25f;int i=Mathf.FloorToInt(z);var a=Front(i);var b=Front(i+1);
            if(!a.HasValue||!b.HasValue)return 0;float y=Mathf.Lerp(a.Value.y,b.Value.y,z-i);
            return (1-Smooth(.55f,1.45f,Mathf.Abs(p.x)))*(1-Smooth(.51f,.78f,gap))*Smooth(-.25f,-.08f,gap)*(1-Smooth(.12f,.50f,p.y-y))*(1-Smooth(.55f,1.20f,y-p.y));
        }
        Vector3? Center(int i,bool fitted)
        {
            var cache=fitted?fittedCenters:freeCenters;if(cache.ContainsKey(i))return cache[i];var hit=Front(i);Vector3? result=null;
            if(hit.HasValue)
            {
                Vector3 p=hit.Value,delta=Vector3.zero;
                if(fitted)delta=body.Fitted(p,1);
                else
                {
                    float low=0,high=8;
                    for(int j=0;j<10;j++){float mid=(low+high)/2;var q=p-Vector3.up*mid;if(body.Nearest(q).Signed(q)<2)low=mid;else high=mid;}
                    p.y-=(low+high)/2;
                    foreach(float x in new[]{-.25f,.25f})for(int j=-1;j<=1;j++)
                    {float f;delta+=Sample(new Vector3(x,p.y+j*.30f,p.z),1,out f)*f*(j==0?2:1)/8;}
                }
                delta.x=0;result=delta;
            }
            cache[i]=result;return result;
        }
        Vector3 CenterSpline(float z,bool fitted,Vector3 fallback)
        {
            z/=1.25f;int i=Mathf.FloorToInt(z);float t=z-i;
            float[] w={Mathf.Pow(1-t,3)/6,(3*t*t*t-6*t*t+4)/6,(-3*t*t*t+3*t*t+3*t+1)/6,t*t*t/6};
            Vector3 sum=Vector3.zero;float count=0;
            for(int k=0;k<4;k++){var p=Center(i+k-1,fitted);if(p.HasValue){sum+=p.Value*w[k];count+=w[k];}}
            return count>0?sum/count:fallback;
        }
        internal Vector3[] Generate(Vector3[] p,int[] triangles,Action<float> progress=null)
        {
            int n=p.Length;var result=(Vector3[])p.Clone();if(strength<=0)return result;
            var gap=new float[n];var anchor=new float[n];var motion=new float[n];var mobility=new float[n];var center=new float[n];
            var edges=new HashSet<int>[n];for(int i=0;i<n;i++)edges[i]=new HashSet<int>();
            for(int t=0;t<triangles.Length;t+=3)for(int k=0;k<3;k++){int a=triangles[t+k],b=triangles[t+(k+1)%3];edges[a].Add(b);edges[b].Add(a);}
            // Unity splits vertices at UV/normal seams; reconnect coincident positions for geodesic propagation.
            var weld=new Dictionary<Vector3Int,int>();
            for(int i=0;i<n;i++)
            {
                var key=Vector3Int.RoundToInt(p[i]*10000);int j;
                if(weld.TryGetValue(key,out j)){edges[i].Add(j);edges[j].Add(i);}else weld[key]=i;
                var h=body.Nearest(p[i]);gap[i]=h.Signed(p[i]);motion[i]=h.delta.magnitude;var peak=p[i].x<0?profile.leftPeak:profile.rightPeak;
                float lower=1-Smooth(-4,-3.25f,p[i].z-peak.z),stationary=1-Smooth(.025f,.25f,motion[i]);
                float close=1-Smooth(.18f,.58f,gap[i]);float returned=Smooth(1.65f,3.85f,h.point.y-peak.y);
                anchor[i]=lower*stationary*Mathf.Max(close,returned*(1-Smooth(.32f,.78f,-h.normal.z))*(1-Smooth(.55f,1.25f,gap[i])));
                // Release the upper corset when the expanded breast reaches it.
                float swept=gap[i]-shaped.Nearest(p[i]).Signed(p[i]);
                anchor[i]*=1-Smooth(.02f,.35f,swept);
                if(i%1024==0)progress?.Invoke(.2f*i/n);
            }
            var distances=Enumerable.Repeat(float.PositiveInfinity,n).ToArray();
            var queue=new SortedSet<(float distance,int index)>();
            for(int i=0;i<n;i++)
            {
                var peak=p[i].x<0?profile.leftPeak:profile.rightPeak;
                if(motion[i]>.25f&&Mathf.Abs(p[i].z-peak.z)<=1.75f&&Mathf.Abs(p[i].x-peak.x)<=3.2f&&p[i].y>=peak.y-3&&p[i].y<=peak.y+1.6f)
                {distances[i]=0;queue.Add((0,i));}
            }
            while(queue.Count>0)
            {
                var q=queue.Min;queue.Remove(q);if(q.distance!=distances[q.index])continue;
                foreach(int j in edges[q.index])
                {
                    float a=Mathf.Max(anchor[q.index],anchor[j]);if(a>=1)continue;
                    float d=q.distance+Vector3.Distance(p[q.index],p[j])*(1+3*a);
                    if(d<13&&d<distances[j]){queue.Remove((distances[j],j));distances[j]=d;queue.Add((d,j));}
                }
            }
            for(int i=0;i<n;i++)
            {
                Vector3 v=p[i],peak=v.x<0?profile.leftPeak:profile.rightPeak;float height=v.z-peak.z;
                float front=1-Smooth(2.6f,4.5f,v.y-peak.y),upper=Smooth(1.6f,3.6f,height);
                float amount=Mathf.Max(Smooth(-4.2f,-2.15f,height)*(front+(1-front)*upper),1-Smooth(6.5f,13,distances[i]));
                float close=1-Smooth(.18f,.60f,gap[i]);mobility[i]=amount*(1-Mathf.Max(close*(1-Smooth(-4.45f,-2.20f,height)),anchor[i]));
                float swept=gap[i]-shaped.Nearest(v).Signed(v);
                mobility[i]=Mathf.Max(mobility[i],Smooth(.02f,.35f,swept)*Smooth(-8,-5,height));
                if(mobility[i]<=0)continue;
                float influence;Vector3 delta=Sample(v,1-Mathf.Max(close,anchor[i]),out influence)*influence;
                var h=body.Nearest(v);
                float blend=(1-Smooth(.24f,1.25f,Mathf.Abs(v.x)))*Smooth(.60f,1.25f,gap[i])*(1-Smooth(2.65f,3.55f,gap[i]))*Smooth(.15f,.50f,-h.normal.y)*Smooth(0,.45f,influence);
                if(blend>0)delta=Vector3.Lerp(delta,CenterSpline(v.z,false,delta),blend);
                delta*=mobility[i];float fit=close*(1-Smooth(-2.25f,-.75f,height));
                if(fit>0)delta=Vector3.Lerp(delta,body.Fitted(v,mobility[i]),fit);
                center[i]=CenterWeight(v,gap[i]);
                if(center[i]>0)delta=Vector3.Lerp(delta,CenterSpline(v.z,true,delta)*Smooth(0,.30f,mobility[i]),center[i]);
                result[i]=v+delta*strength;
                if(i%512==0)progress?.Invoke(.2f+.5f*i/n);
            }
            ContactBands(p,result,gap,anchor,mobility,center);
            SmoothDrape(p,result,edges,gap,mobility);
            // Bounded correction: do not move intentionally buried seams or stationary torso vertices.
            var initial=(Vector3[])result.Clone();
            for(int pass=0;pass<8;pass++)
            {
                var needed=new float[n];var normals=new Vector3[n];
                for(int i=0;i<n;i++)
                {
                    if(mobility[i]<=0||gap[i]<-.45f||(result[i]-p[i]).sqrMagnitude<1e-10f)continue;
                    var h=shaped.Nearest(result[i]);float g=h.Signed(result[i]);normals[i]=h.normal;
                    if(g<.08f)needed[i]=.10f*Mathf.Min(1,strength)-g;
                }
                var next=(Vector3[])result.Clone();
                for(int i=0;i<n;i++)
                {
                    if(mobility[i]<=0||gap[i]<-.45f)continue;
                    float lift=needed[i];foreach(int j in edges[i]){float d=Vector3.Distance(p[i],p[j]);if(d<.43f)lift=Mathf.Max(lift,needed[j]*(1-Smooth(0,.43f,d)));}
                    if(lift<=0)continue;
                    var h=shaped.Nearest(result[i]);float limit=2.0f*Mathf.Min(1,strength)*Smooth(0,.15f,mobility[i]);
                    float used=Vector3.Distance(result[i],initial[i]);next[i]+=h.normal*Mathf.Min(lift,Mathf.Max(0,limit-used));
                }
                result=next;progress?.Invoke(.7f+.03f*pass);
            }
            // Coincident Unity vertices must receive precisely the same displacement to avoid open UV seams.
            var sums=new Dictionary<Vector3Int,(Vector3 sum,int count)>();
            for(int i=0;i<n;i++){var k=Vector3Int.RoundToInt(p[i]*10000);var a=sums.ContainsKey(k)?sums[k]:default;sums[k]=(a.sum+result[i]-p[i],a.count+1);}
            affected=remaining=0;
            for(int i=0;i<n;i++)
            {
                var a=sums[Vector3Int.RoundToInt(p[i]*10000)];result[i]=p[i]+a.sum/a.count;
                if((result[i]-p[i]).sqrMagnitude>1e-10f){affected++;if(gap[i]>=-.45f&&shaped.Nearest(result[i]).Signed(result[i])<-.0015f)remaining++;}
            }
            progress?.Invoke(1);return result;
        }




        internal bool PreserveOrnament(Vector3[] p,Vector3[] result,string label){
            string name=label.ToLowerInvariant();bool hint=new[]{"brooch","buckle","button","emblem","ribbon","bow","ブローチ","バックル","リボン"}.Any(name.Contains);if(!hint||p.Length<12)return false;
            var bounds=new Bounds(p[0],Vector3.zero);foreach(var v in p)bounds.Encapsulate(v);if(bounds.size.x>12||bounds.size.z>10||bounds.size.y>6||bounds.size.magnitude<1)return false;
            var center=bounds.center;float h=center.z-profile.leftPeak.z;if(h< -6||h>6||Mathf.Abs(center.x)>12||body.Nearest(center).distance>5)return false;
            var delta=result.Select((v,i)=>v-p[i]).Aggregate(Vector3.zero,(a,b)=>a+b)/p.Length;if(delta.magnitude<.1f)return false;
            for(int i=0;i<p.Length;i++)result[i]=p[i]+delta;return true;
        }


        internal void GuardTriangles(Vector3[] p,Vector3[] result,int[] triangles)
        {
            if(strength<=0)return;
            var samples=new[]{new Vector3(1f/3,1f/3,1f/3),new Vector3(.5f,.5f,0),new Vector3(.5f,0,.5f),new Vector3(0,.5f,.5f)};
            var eligible=new List<int>();
            for(int t=0;t<triangles.Length;t+=3){int a=triangles[t],b=triangles[t+1],c=triangles[t+2];var v=(p[a]+p[b]+p[c])/3;float h=v.z-profile.leftPeak.z;
                if(h< -8||h>6||Mathf.Abs(v.x)>16||v.y>1)continue;
                if((result[a]-p[a]).sqrMagnitude+(result[b]-p[b]).sqrMagnitude+(result[c]-p[c]).sqrMagnitude<1e-8f)continue;
                if(body.Nearest(v).Signed(v)<-.45f)continue;eligible.Add(t);
            }
            for(int pass=0;pass<8;pass++){
                var pushes=new Vector3[p.Length];var force=new float[p.Length];bool changed=false;
                foreach(int t in eligible){int a=triangles[t],b=triangles[t+1],c=triangles[t+2];foreach(var w in samples){var q=result[a]*w.x+result[b]*w.y+result[c]*w.z;var hit=shaped.Nearest(q);float gap=hit.Signed(q);if(gap>=.10f)continue;
                    float lift=Mathf.Min(.6f,.14f-gap);foreach(int i in new[]{a,b,c})if(lift>force[i]){force[i]=lift;pushes[i]=hit.normal*lift;}changed=true;
                }}
                if(!changed)break;for(int i=0;i<p.Length;i++)result[i]+=pushes[i];
            }
            foreach(var g in Enumerable.Range(0,p.Length).GroupBy(i=>Vector3Int.RoundToInt(p[i]*10000))){var delta=g.Aggregate(Vector3.zero,(sum,i)=>sum+result[i]-p[i])/g.Count();foreach(int i in g)result[i]=p[i]+delta;}
        }

        internal int DrapeHangingParts(Vector3[] p,Vector3[] result,int[] triangles,Action<string> log=null)
        {
            // Geometric connected components, including UV seams. No renderer/object names.
            int changedParts=0;int n=p.Length;var parent=Enumerable.Range(0,n).ToArray();
            Func<int,int> find=null;find=i=>parent[i]==i?i:(parent[i]=find(parent[i]));
            Action<int,int> join=(a,b)=>{a=find(a);b=find(b);if(a!=b)parent[b]=a;};
            for(int i=0;i<triangles.Length;i+=3){join(triangles[i],triangles[i+1]);join(triangles[i],triangles[i+2]);}
            var welded=new Dictionary<Vector3Int,int>();for(int i=0;i<n;i++){var k=Vector3Int.RoundToInt(p[i]*1000);int j;if(welded.TryGetValue(k,out j))join(i,j);else welded[k]=i;}
            // Separate meshes can meet at a clasp without sharing a vertex.
            // Join nearby component endpoints before classifying the complete hanging strip.
            const float joinDistance=.35f;var buckets=new Dictionary<Vector3Int,List<int>>();
            for(int i=0;i<n;i++){var cell=Vector3Int.FloorToInt(p[i]/joinDistance);for(int x=-1;x<=1;x++)for(int y=-1;y<=1;y++)for(int z=-1;z<=1;z++){List<int> near;if(!buckets.TryGetValue(cell+new Vector3Int(x,y,z),out near))continue;foreach(int j in near)if(find(i)!=find(j)&&(p[i]-p[j]).sqrMagnitude<joinDistance*joinDistance)join(i,j);}List<int> bucket;if(!buckets.TryGetValue(cell,out bucket))buckets[cell]=bucket=new List<int>();bucket.Add(i);}
            foreach(var group in Enumerable.Range(0,n).GroupBy(i=>find(i))){var ids=group.ToArray();if(ids.Length<24)continue;var b=new Bounds(p[ids[0]],Vector3.zero);foreach(int i in ids)b.Encapsulate(p[i]);
                if(b.size.z>6&&b.size.x<3)log?.Invoke("垂下候補 size="+b.size+" top="+b.max.z+" peak="+profile.leftPeak.z+" attachment="+ids.Where(i=>p[i].z>b.max.z-.5f).Average(i=>body.Nearest(p[i]).distance));
                if(b.size.z<6||b.size.x>2.5f||b.size.z<4*b.size.x||Mathf.Abs(b.center.x)>12||b.max.z<profile.leftPeak.z+2||b.min.z>profile.leftPeak.z-2)continue;
                var upper=ids.Where(i=>p[i].z>b.max.z-.5f).ToArray();if(upper.Length==0||upper.Average(i=>body.Nearest(p[i]).distance)>2)continue;
                var lower=ids.Where(i=>p[i].z<b.center.z).ToArray();if(lower.Length==0||lower.Count(i=>body.Nearest(p[i]).distance>.7f)<lower.Length*.25f)continue;
                var points=ids.Select(i=>p[i]).ToArray();var moved=ids.Select(i=>result[i]).ToArray();DrapeStrip(points,moved);for(int i=0;i<ids.Length;i++)result[ids[i]]=moved[i];changedParts++;
            }
        return changedParts;
        }
        void DrapeStrip(Vector3[] p,Vector3[] result)
        {
            float top=p.Max(v=>v.z),bottom=p.Min(v=>v.z);if(top-bottom<5)return;
            const int count=64;float step=(top-bottom)/(count-1);var old=new float[count];var target=new float[count];float x=p.Average(v=>v.x);
            for(int k=0;k<count;k++){float z=top-k*step;var band=p.OrderBy(v=>Mathf.Abs(v.z-z)).Take(Mathf.Max(4,p.Length/100)).ToArray();old[k]=band.Average(v=>v.y);float f;target[k]=old[k]+Sample(new Vector3(x,old[k],z),1,out f).y*f*strength;var hit=shaped.Front(x,z);if(hit.HasValue&&z>profile.leftPeak.z-6)target[k]=Mathf.Min(target[k],hit.Value.y-.22f);if(k>0&&z<profile.leftPeak.z)target[k]=Mathf.Min(target[k],target[k-1]);}
            for(int pass=0;pass<12;pass++){var next=(float[])target.Clone();for(int k=1;k<count-1;k++)next[k]=Mathf.Min(target[k],(target[k-1]+2*target[k]+target[k+1])/4);target=next;}
            for(int i=0;i<p.Length;i++){float t=Mathf.Clamp((top-p[i].z)/step,0,count-1.001f);int k=(int)t;float d=Mathf.Lerp(target[k]-old[k],target[k+1]-old[k+1],t-k);result[i]=p[i]+new Vector3(0,d,0);}
        }
        void ContactBands(Vector3[] p,Vector3[] result,float[] gap,float[] anchors,float[] mobility,float[] center)
        {
            var levels=new Dictionary<int,float>();
            for(int i=0;i<p.Length;i++)
            {
                if(center[i]<.45f||mobility[i]<=0)continue;
                var h=shaped.Nearest(result[i]);float g=h.Signed(result[i]);if(h.normal.y>-.35f||g>=-.008f*strength)continue;
                float needed=Mathf.Min(.1f*strength,(Mathf.Min(gap[i],0)-g+.008f*strength)/-h.normal.y);
                int level=Mathf.RoundToInt(p[i].z/.25f);float current;levels.TryGetValue(level,out current);levels[level]=Mathf.Max(current,needed);
            }
            for(int i=0;i<p.Length;i++)if(center[i]>0&&mobility[i]>0)
            {
                float drift=0;int level=Mathf.RoundToInt(p[i].z/.25f);
                for(int j=level-4;j<=level+4;j++){float lift;if(levels.TryGetValue(j,out lift))drift=Mathf.Max(drift,lift*(1-Smooth(0,1,Mathf.Abs(p[i].z-j*.25f))));}
                result[i].y-=Mathf.Min(1,mobility[i]/.30f)*center[i]*drift;
            }
            var seeds=new Dictionary<int,Vector3>();var weights=new Dictionary<int,float>();
            for(int i=0;i<p.Length;i++)
            {
                float height=p[i].z-profile.leftPeak.z;if(height<=-6||height>=-2.8f||anchors[i]>=1)continue;
                float w=Smooth(-6,-4.9f,height)*(1-Smooth(-3.3f,-2.8f,height))*Smooth(-.055f,-.005f,gap[i])*(1-Smooth(.17f,.32f,gap[i]))*(1-anchors[i])*(1-center[i]);
                if(w<=0)continue;weights[i]=w;
                var h=shaped.Nearest(result[i]);float current=h.Signed(result[i]),still=shaped.Nearest(p[i]).Signed(p[i]);
                if(current<.01f*strength&&gap[i]-still>.035f*strength)seeds[i]=h.normal*(Mathf.Min(.30f*strength,.045f*strength-current)*w);
            }
            foreach(var pair in weights)
            {
                int i=pair.Key;Vector3 direction=Vector3.zero;float force=0;
                foreach(var seed in seeds)
                {
                    float distance=Vector3.Distance(p[i],p[seed.Key]);if(distance>.82f)continue;
                    Vector3 push=seed.Value*(1-Smooth(0,.82f,distance));direction+=push;force=Mathf.Max(force,push.magnitude);
                }
                if(direction.sqrMagnitude>1e-12f){result[i]+=direction.normalized*(force*pair.Value);mobility[i]=Mathf.Max(mobility[i],pair.Value);}
            }
        }
        void SmoothDrape(Vector3[] p,Vector3[] result,HashSet<int>[] edges,float[] gap,float[] mobility)
        {
            int n=p.Length;var size=new int[n];var seen=new bool[n];
            for(int i=0;i<n;i++)if(!seen[i])
            {
                var part=new List<int>{i};seen[i]=true;
                for(int k=0;k<part.Count;k++)foreach(int j in edges[part[k]])if(!seen[j]){seen[j]=true;part.Add(j);}
                foreach(int j in part)size[j]=part.Count;
            }
            var weight=new float[n];
            for(int i=0;i<n;i++)
            {
                float height=p[i].z-profile.leftPeak.z;
                if(size[i]>=200&&mobility[i]>0&&height>-8.2f&&height<-2.7f&&edges[i].Count>=2)
                    weight[i]=Smooth(.48f,.95f,gap[i])*Smooth(-8.2f,-6.8f,height)*(1-Smooth(-3.9f,-2.7f,height));
            }
            var original=result.Select((v,i)=>v-p[i]).ToArray();var current=(Vector3[])original.Clone();
            for(int pass=0;pass<8;pass++)
            {
                var next=(Vector3[])current.Clone();
                for(int i=0;i<n;i++)if(weight[i]>0)
                {
                    Vector3 avg=Vector3.zero;float total=0;
                    foreach(int j in edges[i]){float w=1/Mathf.Max(.08f,Vector3.Distance(p[i],p[j]));avg+=current[j]*w;total+=w;}
                    next[i]=original[i]+Vector3.ClampMagnitude((avg/total-original[i])*(.83f*weight[i]),.5f);
                }
                current=next;
            }
            for(int i=0;i<n;i++)if(weight[i]>0)result[i]=p[i]+current[i];
        }
    }
}

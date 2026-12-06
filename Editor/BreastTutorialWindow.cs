using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Video;

namespace Wakorie.AddBreastBig
{
    public sealed class BreastTutorialWindow : EditorWindow
    {
        const string Url="https://github.com/wako-VRChat/AddBreastBig/releases/download/tutorial-v1/AddBreastBig-tutorial.mp4";
        GameObject host;
        VideoPlayer player;
        string status="動画を読み込んでいます…";
        bool failed;
        float volume=.7f;
        double started;

        internal static void Open()
        {
            var window=GetWindow<BreastTutorialWindow>("BreastBig チュートリアル");
            window.minSize=new Vector2(560,380);window.Show();
        }
        void OnEnable()
        {
            EditorApplication.update+=Tick;
            AssemblyReloadEvents.beforeAssemblyReload+=Release;
            EditorApplication.playModeStateChanged+=PlayModeChanged;
            EditorApplication.delayCall+=StartVideo;
        }
        void OnDisable()
        {
            EditorApplication.update-=Tick;
            AssemblyReloadEvents.beforeAssemblyReload-=Release;
            EditorApplication.playModeStateChanged-=PlayModeChanged;
            EditorApplication.delayCall-=StartVideo;
            Release();
        }
        void PlayModeChanged(PlayModeStateChange change)
        {
            if(change==PlayModeStateChange.ExitingEditMode||change==PlayModeStateChange.ExitingPlayMode)Release();
            if(change==PlayModeStateChange.EnteredEditMode||change==PlayModeStateChange.EnteredPlayMode)StartVideo();
        }
        void StartVideo()
        {
            if(!this)return;
            Release();failed=false;status="GitHubから動画を読み込んでいます…";started=EditorApplication.timeSinceStartup;
            host=new GameObject("BreastBig Tutorial Player"){hideFlags=HideFlags.HideAndDontSave};
            player=host.AddComponent<VideoPlayer>();player.playOnAwake=false;
            player.source=VideoSource.Url;player.url=Url;
            player.renderMode=VideoRenderMode.APIOnly;
            player.audioOutputMode=VideoAudioOutputMode.Direct;
            player.waitForFirstFrame=true;player.skipOnDrop=true;
            player.prepareCompleted+=Prepared;player.errorReceived+=Error;player.loopPointReached+=Ended;
            player.Prepare();
        }
        void Prepared(VideoPlayer p)
        {
            if(p!=player)return;
            for(ushort i=0;i<p.audioTrackCount;i++)p.SetDirectAudioVolume(i,volume);
            status="";p.Play();Repaint();
        }
        void Error(VideoPlayer p,string error){failed=true;status="動画を再生できませんでした。再試行するか、ブラウザで開いてください。\n"+error;Repaint();}
        void Ended(VideoPlayer p){status="再生が終了しました。";Repaint();}
        void Release()
        {
            if(player){player.prepareCompleted-=Prepared;player.errorReceived-=Error;player.loopPointReached-=Ended;player.Stop();}
            if(host)DestroyImmediate(host);host=null;player=null;
        }
        void Tick()
        {
            if(!player)return;
            if(!EditorApplication.isPlaying)EditorApplication.QueuePlayerLoopUpdate();
            if(!player.isPrepared&&!failed&&EditorApplication.timeSinceStartup-started>60)
            {failed=true;status="読み込みに時間がかかっています。再試行するか、ブラウザで開いてください。";}
            Repaint();
        }
        void OnGUI()
        {
            EditorGUILayout.LabelField("AddBreastBig チュートリアル",EditorStyles.boldLabel);
            var rect=GUILayoutUtility.GetRect(100,100,GUILayout.ExpandWidth(true),GUILayout.ExpandHeight(true));
            EditorGUI.DrawRect(rect,Color.black);
            if(player&&player.texture)GUI.DrawTexture(rect,player.texture,ScaleMode.ScaleToFit,false);
            if(!string.IsNullOrEmpty(status))EditorGUILayout.HelpBox(status,failed?MessageType.Warning:MessageType.Info);
            using(new EditorGUI.DisabledScope(!player||!player.isPrepared||failed))
            {
                using(new EditorGUILayout.HorizontalScope())
                {
                    if(GUILayout.Button(player&&player.isPlaying?"一時停止":"再生",GUILayout.Width(80)))
                    {
                        if(player.isPlaying)player.Pause();else{if(player.time>=player.length-.1)player.time=0;status="";player.Play();}
                    }
                    double length=player&&player.isPrepared?player.length:0,time=player&&player.isPrepared?player.time:0;
                    using(new EditorGUI.DisabledScope(!player||!player.canSetTime||length<=0))
                    {
                        EditorGUI.BeginChangeCheck();float next=GUILayout.HorizontalSlider((float)time,0,(float)Math.Max(1,length));
                        if(EditorGUI.EndChangeCheck())player.time=next;
                    }
                    GUILayout.Label(Stamp(time)+" / "+Stamp(length),GUILayout.Width(105));
                }
                EditorGUI.BeginChangeCheck();volume=EditorGUILayout.Slider("音量",volume,0,1);
                if(EditorGUI.EndChangeCheck()&&player)for(ushort i=0;i<player.audioTrackCount;i++)player.SetDirectAudioVolume(i,volume);
            }
            using(new EditorGUILayout.HorizontalScope())
            {
                if(GUILayout.Button("再読み込み"))StartVideo();
                if(GUILayout.Button("ブラウザで開く"))Application.OpenURL("https://wako-vrchat.github.io/AddBreastBig/");
            }
        }
        static string Stamp(double value)
        {
            if(double.IsNaN(value)||double.IsInfinity(value)||value<0)value=0;
            int seconds=(int)value;return (seconds/60).ToString("00")+":"+(seconds%60).ToString("00");
        }
    }
}

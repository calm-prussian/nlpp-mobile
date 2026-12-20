using System;
using System.IO;
using System.Collections.Generic;
using LovePlus.Content;
using UnityEngine;

namespace LovePlus.Demo.Bee
{
    internal sealed class TwinSound : IDisposable
    {
        readonly AudioSource music, intro, effects, voice;
        readonly string root;
        readonly Dictionary<int,AudioClip> clips=new Dictionary<int,AudioClip>();
        bool disabled;
        internal TwinSound(GameObject host,Vector3 volume)
        {
            music=host.AddComponent<AudioSource>(); intro=host.AddComponent<AudioSource>();
            effects=host.AddComponent<AudioSource>();
            music.volume=intro.volume=volume.x*.7f;
            effects.volume=volume.y; voice=host.AddComponent<AudioSource>(); voice.volume=volume.z;
            var path=LovePlusResources.ActiveRomDirectoryPath;
            if(!string.IsNullOrEmpty(path)) root=Path.Combine(path,"audio/portable");
        }

        internal void Pause(bool paused)
        {
            foreach(var source in new[]{music,intro,effects,voice}) if(source)
            {
                if(paused) source.Pause(); else source.UnPause();
            }
        }

        AudioClip Read(string relative)
        {
            var path=Path.Combine(root,relative+".ogg");
            if(!File.Exists(path)) return null;
            return LovePlusVorbisDecoder.Decode(File.ReadAllBytes(path),relative);
        }

        internal void Cue(int n)
        {
            var output=n>=36?voice:effects;
            if(root==null || disabled || output.volume<=0) return;
            try
            {
                if(!clips.TryGetValue(n,out var clip))
                    {
                    int index=n>=36?n:n-1;
                    string key=n>=36?$"VX_MG2_{n-35:D3}":$"SE_MG2_{n:D3}";
                    clips[n]=clip=Read($"sequences/LP2_CTR_MG2_Twinbee/{index:D4}_SAR_{key}_layer00");
                }
                if(clip) output.PlayOneShot(clip);
            }
            catch(Exception e){ disabled=true; Debug.LogWarning(e.Message); }
        }

        void Stop(AudioSource source)
        {
            if(!source) return;
            source.Stop();
            var clip=source.clip; source.clip=null;
            if(clip) UnityEngine.Object.Destroy(clip);
        }

        internal void Track(int n)
        {
            Stop(music); Stop(intro);
            if(root==null || disabled || music.volume<=0) return;
            try
            {
                string stem=$"streams/STRM_BGM_MG2_{n:D3}";
                music.clip=Read(stem+".loop");
                music.loop=music.clip!=null;
                if(!music.loop) music.clip=Read(stem);
                if(!music.clip) return;
                intro.clip=Read(stem+".intro");
                if(!intro.clip){music.Play(); return;}
                double start=AudioSettings.dspTime+.06;
                intro.PlayScheduled(start);
                music.PlayScheduled(start+(double)intro.clip.samples/intro.clip.frequency);
            }
            catch(Exception e){disabled=true; Debug.LogWarning(e.Message);}
        }

        public void Dispose()
        {
            Stop(music); Stop(intro);
            foreach(var clip in clips.Values) if(clip) UnityEngine.Object.Destroy(clip);
        }
    }
}

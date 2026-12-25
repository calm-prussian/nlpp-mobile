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
        readonly bool kung;

        internal TwinSound(GameObject host,Vector3 volume,bool kungFu=false)
        {
            kung=kungFu;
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
            var output=n>=(kung?11:36)?voice:effects;
            if(root==null || output.volume<=0) return;
            if(!clips.TryGetValue(n,out var clip))
            {
                try
                {
                    int index=kung || n<36?n-1:n;
                    string bank=kung?"MG3_YieAr":"MG2_Twinbee";
                    string key=kung ? (n>10?$"VX_MG3_{n-10:D3}":$"SE_MG3_{n:D3}")
                        : (n>=36?$"VX_MG2_{n-35:D3}":$"SE_MG2_{n:D3}");
                    clip=Read($"sequences/LP2_CTR_{bank}/{index:D4}_SAR_{key}_layer00");
                }
                catch(Exception e)
                {
                    Debug.LogWarning($"TwinSound cue {n} failed: {e.Message}");
                    clip=null;
                }
                clips[n]=clip;
            }
            if(clip) output.PlayOneShot(clip);
        }

        void Stop(AudioSource source)
        {
            if(!source) return;
            source.Stop();
            var clip=source.clip; source.clip=null;
            if(clip) UnityEngine.Object.Destroy(clip);
        }

        internal void StopMusic()
        {
            Stop(music);
            Stop(intro);
        }

        internal void Track(int n)
        {
            Stop(music); Stop(intro);
            if(root==null || music.volume<=0) return;
            try
            {
                string stem=kung?$"sequences/LP2_CTR/{645+n:D4}_BGM_MG3_{n:D3}_layer00":$"streams/STRM_BGM_MG2_{n:D3}";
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
            catch(Exception e)
            {
                Stop(music); Stop(intro);
                Debug.LogWarning($"TwinSound track {n} failed: {e.Message}");
            }
        }

        public void Dispose()
        {
            Stop(music); Stop(intro);
            foreach(var clip in clips.Values) if(clip) UnityEngine.Object.Destroy(clip);
        }
    }
}

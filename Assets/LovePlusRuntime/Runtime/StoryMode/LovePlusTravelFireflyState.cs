using System;
namespace LovePlus.Scenario
{
    /// <summary>Scene14 original5a1d9c/5a337c. Twenty independent sprites;
    /// update and random consumption belong to the scenario stream.</summary>
    public sealed class LovePlusTravelFireflyState
    {
        public sealed class Particle
        {
            public bool Active;
            public float Elapsed,Duration,X,Y,Z,Scale,Alpha,Angle,Speed,AngularSpeed;
            public float DisplayX,DisplayY;
        }
        public Particle[] Particles { get; }=new Particle[20];
        public int Cursor { get; private set; }
        public float Timer { get; private set; }
        private readonly Func<uint,uint> random;
        private readonly Func<float> unit;
        public LovePlusTravelFireflyState(Func<uint,uint> nativeRandom,Func<float> nativeUnit)
        {
            random=nativeRandom??throw new ArgumentNullException(nameof(nativeRandom));
            unit=nativeUnit??throw new ArgumentNullException(nameof(nativeUnit));
            for(var i=0;i<Particles.Length;i++)Particles[i]=new Particle();
        }
        public void Spawn(int position)
        {
            var duration=unit()*2f+10f;
            var x=unit()*200f;
            if(random(100)<50)x=-x;
            var y=random(100)<50?-300f:300f;
            var angle=y>0?3.1415927f:0f;
            y-=160f;
            var scale=unit()+1f;
            angle=(unit()*.5235988f-.2617994f)+angle;
            var speed=unit()*50f+50f;
            var angular=unit()*.2617994f;
            if(random(100)<50)angular=-angular;
            var particle=Particles[Cursor];
            particle.Active=true;particle.Elapsed=0;particle.Duration=duration;
            particle.X=x;particle.Y=y-position;particle.Z=0;particle.Scale=scale;particle.Alpha=0;
            particle.DisplayX=x;particle.DisplayY=y-position;
            particle.Angle=angle;particle.Speed=speed;particle.AngularSpeed=angular;
            Cursor=Cursor<19?Cursor+1:0;
        }
        public void Advance(float deltaSeconds,int position)
        {
            Timer+=deltaSeconds;
            if(Timer>=.6f){Timer=0;Spawn(position);}
            foreach(var particle in Particles)
            {
                if(!particle.Active)continue;
                var alpha=1f;
                if(particle.Elapsed<.2f)alpha=LovePlusLoverBiorhythm.SinRadians(particle.Elapsed*7.853982f);
                else if(particle.Duration-particle.Elapsed<.2f)
                    alpha=LovePlusLoverBiorhythm.SinRadians((particle.Duration-particle.Elapsed)*1.5707964f*5f);
                particle.Alpha=alpha;particle.DisplayX=particle.X;particle.DisplayY=particle.Y;
                var distance=particle.Speed*deltaSeconds;
                particle.X+=distance*LovePlusLoverBiorhythm.SinRadians(particle.Angle);
                particle.Y+=distance*LovePlusLoverBiorhythm.CosRadians(particle.Angle);
                particle.Angle+=particle.AngularSpeed*deltaSeconds;
                particle.Elapsed+=deltaSeconds;
                if(particle.Elapsed>=particle.Duration)particle.Active=false;
            }
        }
    }
}

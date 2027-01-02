using System;

namespace NewIEMod
{
    [Serializable]
    public struct WatcherTuning
    {
        [Serializable]
        public struct DisplayOptions
        {
            public bool SeparateWidth, CustomColors, MuteMinimized, PauseOnBlur;
            public float Engagement, Music, Dialogue, Effects, Alpha;
            public int Friendly, Hostile;
        }
        [Serializable]
        public struct MotionOptions
        {
            public bool OnTravel, AfterCombat, OnArrival;
            public float Walk, Run, Scout;
        }
        [Serializable]
        public struct CameraOptions
        {
            public bool Bounds, Remember, ReverseX, ReverseY;
            public float Min, Max, Step, Pan;
        }
        [Serializable]
        public struct SpeedOptions
        {
            public int Fast, Slow, Combat;
            internal bool Any { get { return Fast != 0 || Slow != 0 || Combat != 0; } }
        }
        public SpeedOptions Speed;
        public DisplayOptions Display;
        public MotionOptions Motion;
        public CameraOptions Camera;
        internal static bool UseTint(bool colorblind,bool stealthed,bool dominated)
        { return !colorblind && !stealthed && !dominated; }
        public static WatcherTuning Defaults
        {
            get
            {
                return new WatcherTuning {
                    Display = new DisplayOptions { Engagement=.03f, Music=100, Dialogue=100, Effects=100,
                        Friendly=0x55ccff, Hostile=0xff9933, Alpha=100 },
                    Motion = new MotionOptions { Walk=1, Run=1, Scout=1 },
                    Camera = new CameraOptions { Min=.5f, Max=2, Step=.1f, Pan=1 }
                };
            }
        }
        internal static float Limit(float v,float low,float high,float fallback)
        {
            return float.IsNaN(v) || float.IsInfinity(v) ? fallback : Math.Max(low,Math.Min(high,v));
        }
        internal void Normalize()
        {
            Display.Music = Limit(Display.Music,0,100,100);
            Display.Dialogue = Limit(Display.Dialogue,0,100,100);
            Display.Effects = Limit(Display.Effects,0,100,100);
            Display.Alpha = Limit(Display.Alpha,10,100,100);
            Display.Friendly &= 0xffffff; Display.Hostile &= 0xffffff;
            Display.Engagement = Limit(Display.Engagement,.005f,.2f,.03f);
            Motion.Walk = Limit(Motion.Walk,.5f,1.5f,1);
            Motion.Run = Limit(Motion.Run,.5f,1.5f,1);
            Motion.Scout = Limit(Motion.Scout,.5f,1.5f,1);
            Camera.Min = Limit(Camera.Min,.5f,1.95f,.5f);
            Camera.Max = Limit(Camera.Max,Camera.Min+.05f,2f,2f);
            Camera.Step = Limit(Camera.Step,.05f,.5f,.1f);
            Camera.Pan = Limit(Camera.Pan,.25f,2f,1);
        }
        internal float Zoom(float requested,float nativeLow,float nativeHigh,float current)
        {
            if (!(nativeLow>0 && nativeHigh>=nativeLow)) return current;
            float low = Camera.Bounds ? Math.Max(nativeLow,Camera.Min) : nativeLow;
            float high = Camera.Bounds ? Math.Min(nativeHigh,Camera.Max) : nativeHigh;
            return high<low ? current : Limit(requested,low,high,current);
        }
    }
}

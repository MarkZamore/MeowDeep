using UnityEngine;
using UnityEngine.InputSystem;

namespace MeowDeep
{
    public sealed class MenuPerformers
    {
        // Lead, left, right: the same coat indices used by the guild wardrobe.
        static readonly int[] MenuCoats = { 0, 4, 5 };
        readonly Transform[] cats=new Transform[3];
        readonly Vector3[] origins=new Vector3[3];
        readonly Quaternion[] facing=new Quaternion[3];
        float reactionEnd, tilt, phase;
        int emotion;
        MenuPerformers()
        {
            for(int i=0;i<3;i++)
            {
                cats[i]=GameObject.Find("MenuCat"+(i+1))?.transform;
                if(!cats[i]) continue;
                var appearance = cats[i].GetComponent<CatAppearance>();
                if (appearance) appearance.SetCoat(MenuCoats[i], cats[i].GetComponentsInChildren<Renderer>(true), null);
                origins[i]=cats[i].localPosition; facing[i]=cats[i].localRotation;
            }
        }
        public static MenuPerformers Locate()=>new MenuPerformers();
        public void React(int focus)
        {
            emotion=(focus==0 || focus==2 || focus==3)?1:focus==5?-1:0;
            reactionEnd=emotion==0?0:Time.unscaledTime+.9f;
        }
        public void Tick(bool reactToCursor)
        {
            phase+=Time.unscaledDeltaTime;
            for(int i=0;i<cats.Length;i++)
            {
                var cat=cats[i]; if(!cat) continue;
                float sway=Mathf.Sin(phase*(.85f+i*.19f)+2.1f*i);
                Vector3 p=origins[i]+Vector3.up*(sway*.025f);
                Quaternion rotation=Quaternion.Euler(0,sway*(2.2f+i),sway*(1.4f+i*.6f));
                if(i==0)
                {
                    float t=1-Mathf.Clamp01((reactionEnd-Time.unscaledTime)/.9f);
                    if(emotion!=0 && t<1)
                    {
                        float curve=Mathf.Sin(t*Mathf.PI);
                        if(emotion>0) p+=Vector3.up*(.14f*curve*Mathf.Abs(Mathf.Sin(t*Mathf.PI*2)));
                        rotation*=Quaternion.Euler(emotion<0?17*curve:-9*curve,tilt,emotion>0?curve*7:0);
                    }
                    else
                    {
                        var m=Mouse.current;
                        float x=m!=null?m.position.ReadValue().x/Mathf.Max(1,Screen.width):.65f;
                        float target=reactToCursor?Mathf.Clamp((x-.64f)*65,-32,26):0;
                        tilt=Mathf.Lerp(tilt,target,1-Mathf.Exp(-Time.unscaledDeltaTime*6));
                        rotation*=Quaternion.Euler(0,tilt,0);
                    }
                }
                cat.localPosition=p; cat.localRotation=facing[i]*rotation;
            }
        }
    }
}

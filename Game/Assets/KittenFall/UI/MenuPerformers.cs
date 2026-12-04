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
        readonly Animator leadAnimator;
        float tilt, phase;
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
            if (cats[0]) leadAnimator = cats[0].GetComponentInChildren<Animator>();
        }
        public static MenuPerformers Locate()=>new MenuPerformers();
        public void React(int focus)
        {
            if (!leadAnimator) return;
            string state = focus == 0 || focus == 2 || focus == 3 ? "Joy" : focus == 5 ? "Sad" : "Idle";
            leadAnimator.CrossFadeInFixedTime(state, .12f, 0, 0f);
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
                    var mouse = Mouse.current;
                    float x = mouse != null ? mouse.position.ReadValue().x / Mathf.Max(1, Screen.width) : .65f;
                    float target = reactToCursor ? Mathf.Clamp((x - .64f) * 65, -32, 26) : 0;
                    tilt = Mathf.Lerp(tilt, target, 1 - Mathf.Exp(-Time.unscaledDeltaTime * 6));
                    rotation *= Quaternion.Euler(0, tilt, 0);
                }
                cat.localPosition=p; cat.localRotation=facing[i]*rotation;
            }
        }
    }
}

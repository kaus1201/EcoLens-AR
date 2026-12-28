using System;
using System.Collections;
using System.Collections.Generic;
using EcoLens.Api;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace EcoLens.UI
{
    public partial class UIManager
    {
        static readonly Color Ink = new Color(.035f,.09f,.105f,.97f);
        static readonly Color Mint = new Color(.38f,.96f,.75f);
        static readonly Color Slate = new Color(.115f,.19f,.21f,.98f);
        static Sprite curve;
        TMP_Text connection;
        RectTransform frame, beam, rail;
        Button expand;
        bool compact;
        Coroutine slide, progress;
        static void Round(Image img)
        {
            if (!img) return;
            if (!curve)
            {
                var t = new Texture2D(64,64,TextureFormat.RGBA32,false);
                t.wrapMode = TextureWrapMode.Clamp;
                for (int y=0;y<64;y++)
                    for (int x=0;x<64;x++)
                        t.SetPixel(x,y,new Color(1,1,1,Mathf.Clamp01(32-Vector2.Distance(new Vector2(x,y),Vector2.one*31.5f))));
                t.Apply(false,true);
                curve=Sprite.Create(t,new Rect(0,0,64,64),Vector2.one*.5f,100,0,SpriteMeshType.FullRect,Vector4.one*31);
            }
            img.sprite=curve;
            img.type=Image.Type.Sliced;
        }

        static RectTransform Mark(Transform parent, string name, Color color,float x,float y,float w,float h,float angle=0)
        {
            var img=new GameObject(name,typeof(RectTransform),typeof(Image)).GetComponent<Image>();
            var r=img.rectTransform;
            r.SetParent(parent,false);
            r.sizeDelta=new Vector2(w,h);
            r.anchoredPosition=new Vector2(x,y);
            r.localRotation=Quaternion.Euler(0,0,angle);
            img.raycastTarget=false;
            img.color=color;
            Round(img);
            return r;
        }

        static void Paint(Button button,Color bg,Color fg)
        {
            var img=button.GetComponent<Image>();
            Round(img);
            img.color=bg;
            var text=button.GetComponentInChildren<TMP_Text>(true);
            text.color=fg;
            text.enableAutoSizing=true;
            text.fontSizeMin=19;
            text.fontSizeMax=button.name=="ScanButton"?34:28;
        }

        void StyleHud()
        {
            var top=settingsToggleButton.transform.parent;
            foreach(var panel in new[]{top.gameObject,settingsPanel,loadingBanner,resultCard})
            {
                var img=panel.GetComponent<Image>();
                Round(img);
                img.color=Ink;
            }
            Round(locationText.transform.parent.GetComponent<Image>());
            Round(binBadgeBackground);
            Round(conditionChipTemplate.GetComponent<Image>());
            Round(errorBanner.GetComponent<Image>());
            errorBanner.GetComponent<Image>().color=new Color(.29f,.15f,.07f,.98f);
            warningText.color=new Color(1,.86f,.55f);
            conditionSummaryText.color=Mint;
            var title=top.Find("AppTitle").GetComponent<TMP_Text>();
            title.text="EcoLens";
            title.color=Mint;
            Place(title.rectTransform,new Vector2(.035f,0),new Vector2(.273f,1));
            connection=Instantiate(title,top);
            connection.alignment=TextAlignmentOptions.Center;
            connection.fontSize=24;
            connection.text="Checking";
            Place(connection.rectTransform,new Vector2(.275f,0),new Vector2(.49f,1));
            foreach(var b in new[]{settingsToggleButton,testHealthButton,clearButton,_pickButton,dismissErrorButton})
                Paint(b,Slate,Color.white);
            Paint(scanButton,Mint,Ink);
            Paint(saveServerUrlButton,Mint,Ink);
            settingsToggleButton.GetComponentInChildren<TMP_Text>(true).text="Settings";
            testHealthButton.GetComponentInChildren<TMP_Text>(true).text="Test connection";
            var gear=Mark(settingsToggleButton.transform,"Settings icon",Mint,0,0,26,26);
            gear.anchorMin=gear.anchorMax=new Vector2(.14f,.5f);
            Mark(gear,"Hub",Slate,0,0,12,12);
            for(int i=0;i<8;i++)
                Mark(gear,"Tooth",Mint,14*Mathf.Cos(i*Mathf.PI/4),14*Mathf.Sin(i*Mathf.PI/4),7,7);
            settingsToggleButton.GetComponentInChildren<TMP_Text>(true).margin=new Vector4(40,0,0,0);
            frame=Mark(reticleOverlay.transform,"Focus",Color.clear,0,0,640,640);
            foreach(int x in new[]{-1,1})
                foreach(int y in new[]{-1,1})
                {
                    Mark(frame,"Corner",Mint,x*278,y*320,92,8);
                    Mark(frame,"Corner",Mint,x*320,y*278,8,92);
                }
            beam=Mark(frame,"Scan line",Mint,0,0,630,5);
            var pill=Mark(frame,"Tip",Ink,0,-412,510,78);
            var tip=Instantiate(connection,pill);
            Place(tip.rectTransform,Vector2.zero,Vector2.one);
            tip.text="Position waste in the frame";
            tip.color=Color.white;
            var header=conditionSection.GetComponentInChildren<TMP_Text>(true);
            header.color=Mint;
        }

        void Update()
        {
            if(!frame || !frame.gameObject.activeInHierarchy) return;
            frame.localScale=Vector3.one*(1+.015f*Mathf.Sin(Time.unscaledTime*2));
            beam.gameObject.SetActive(loadingBanner.activeSelf);
            beam.anchoredPosition=Vector2.up*(300*Mathf.Sin(Time.unscaledTime*3));
        }

        void LayoutControls(bool result)
        {
            Place((RectTransform)scanButton.transform,new Vector2(.01f,0),new Vector2(result?.45f:.61f,1));
            Place((RectTransform)_pickButton.transform,new Vector2(result?.47f:.63f,.05f),new Vector2(result?.77f:.99f,.95f));
            if(rail) {rail.gameObject.SetActive(false); Destroy(rail.gameObject);}
            if(expand) expand.gameObject.SetActive(false);
            if(frame) frame.gameObject.SetActive(!result);
            scanButtonLabel.text=result?"Scan Next Item":"Scan Waste";
        }

        void Sheet()
        {
            if(!expand)
            {
                expand=ClonePickerButton(resultCard.transform,"Expand guidance",()=>{
                    compact=_guideScroll.viewport.anchorMax.y>.65f;
                    ResizeSheet(compact?.34f:.78f);
                });
                expand.gameObject.AddComponent<LayoutElement>().preferredHeight=76;
                expand.transform.SetAsFirstSibling();
            }
            expand.gameObject.SetActive(true);
            compact=false;
            ResizeSheet(.65f);
        }

        void ResizeSheet(float height)
        {
            if(slide!=null) StopCoroutine(slide);
            var view=_guideScroll.viewport;
            float start=view.anchorMax.y;
            view.anchorMax=new Vector2(1,height);
            expand.GetComponentInChildren<TMP_Text>().text=height>.65f?"Collapse guidance":"Expand guidance";
            
            slide=StartCoroutine(Animate(t=>{
                if(view) view.anchorMax=new Vector2(1,Mathf.Lerp(start,height,t));
            }));
        }

        static IEnumerator Animate(Action<float> set)
        {
            for(float t=0;t<1;t+=Time.unscaledDeltaTime/.24f)
            {
                set(Mathf.SmoothStep(0,1,t));
                yield return null;
            }
            set(1);
        }

        void ProgressTo(RectTransform bar,float value)
        {
            if(progress!=null) StopCoroutine(progress);
            float start=bar.anchorMax.x;
            progress=StartCoroutine(Animate(t=>{
                if(bar) bar.anchorMax=new Vector2(Mathf.Lerp(start,value,t),1);
            }));
        }

        static RectTransform CheckIcon(Transform parent)
        {
            var dot=Mark(parent,"Step",Mint,43,0,44,44);
            dot.anchorMin=dot.anchorMax=new Vector2(0,.5f);
            Mark(dot,"Empty",Slate,0,0,36,36);
            Mark(dot,"Short",Ink,-7,-3,14,5,-45);
            Mark(dot,"Long",Ink,5,1,24,5,48);
            SetTick(dot,false);
            return dot;
        }

        static void SetTick(RectTransform dot,bool done)
        {
            for(int i=0;i<3;i++) dot.GetChild(i).gameObject.SetActive(i==0?!done:done);
        }

        internal void TestSwitch(int i) => rail.GetComponentsInChildren<Button>()[i].onClick.Invoke();

        public void ItemRail(List<WasteResult> items,WasteResult selected,Action<WasteResult,bool> choose)
        {
            if(items.Count<2) return;
            rail=Mark(resultCard.transform,"Detected items",Ink,0,0,0,100);
            rail.SetSiblingIndex(1);
            rail.GetComponent<Image>().raycastTarget=true;
            rail.gameObject.AddComponent<LayoutElement>().preferredHeight=100;
            rail.gameObject.AddComponent<RectMask2D>();
            var scroll=rail.gameObject.AddComponent<ScrollRect>();
            scroll.viewport=rail;
            scroll.vertical=false;
            scroll.movementType=ScrollRect.MovementType.Clamped;
            var row=Mark(rail,"Items",Color.clear,0,0,items.Count*306,96);
            row.anchorMin=row.anchorMax=row.pivot=new Vector2(0,.5f);
            row.anchoredPosition=Vector2.zero;
            scroll.content=row;
            for(int i=0;i<items.Count;i++)
            {
                var item=items[i];
                bool active=item==selected;
                var b=ClonePickerButton(row,$"{i+1}   {Label(item)}",()=>{
                    if(scanButton.interactable && !active) choose(item,true);
                });
                if(active) Paint(b,Mint,Ink);
                Place((RectTransform)b.transform,new Vector2((float)i/items.Count,0),new Vector2((i+.94f)/items.Count,1));
                if(active) row.anchoredPosition=Vector2.left*Mathf.Clamp(i*306-306,0,Mathf.Max(0,row.sizeDelta.x-rail.rect.width));
            }
        }
    }
}

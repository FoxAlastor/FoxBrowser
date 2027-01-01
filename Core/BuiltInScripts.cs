namespace FoxBrowser.Core;

public static class BuiltInScripts
{
    public const string PasswordBridge = """
      (()=>{
        try{
          if(window.top!==window)return;
          const host=location.hostname.toLowerCase();
          if(location.protocol!=='https:' && host!=='localhost' && host!=='127.0.0.1' && host!=='[::1]')return;
          if(window.__foxPasswordBridge)return;
          window.__foxPasswordBridge=true;
          let lastSignature='',lastSent=0;
          const capture=(form)=>{
            try{
              const scope=form||document;
              const fields=[...scope.querySelectorAll('input[type="password"]')];
              const field=fields.find(x=>x.value);
              if(!field)return;
              const owner=field.form||form;
              const inputs=[...(owner||document).querySelectorAll('input')];
              const userField=inputs.find(x=>x!==field && /^(email|text|tel)$/i.test(x.type) && x.value && !/search|otp|code/i.test((x.name||'')+' '+(x.id||'')));
              const user=userField?.value||'';
              const password=field.value;
              const now=Date.now(),signature=user+'\u0000'+password;
              if(signature===lastSignature && now-lastSent<1500)return;
              lastSignature=signature;lastSent=now;
              window.chrome?.webview?.postMessage(JSON.stringify({type:'fox-password',user,password}));
            }catch{}
          };
          document.addEventListener('submit',e=>capture(e.target),true);
          document.addEventListener('click',e=>{const button=e.target?.closest?.('button,input[type="submit"]');if(!button)return;const form=button.form||button.closest('form');setTimeout(()=>capture(form),0);},true);
          document.addEventListener('keydown',e=>{if(e.key==='Enter'){const form=e.target?.form;setTimeout(()=>capture(form),0);}},true);
        }catch{}
      })();
      """;

    public const string YouTubeNonStop = """
      (()=>{
        try{
          if(window.top!==window || !/(^|\.)youtube\.com$/i.test(location.hostname))return;
          window.__foxNonStopInit=__FOX_ENABLED__;
          if(window.__foxNonStop)return;
          window.__foxNonStop={enabled:window.__foxNonStopInit===true};
          let lastClick=0,timer=0;
          const pattern=/(still\s+(watching|there)|continue\s+watching|продовжити\s+перегляд|ви\s+ще\s+дивит|продолжить\s+просмотр|вы\s+еще\s+смотрите|ещё\s+смотрите)/i;
          const visible=el=>!!el && el.getAttribute('aria-hidden')!=='true' && (el.offsetParent!==null || el.getClientRects().length>0);
          const check=()=>{
            try{
              if(!window.__foxNonStop?.enabled || Date.now()-lastClick<5000)return;
              const selectors=['yt-confirm-dialog-renderer','ytmusic-you-there-renderer','tp-yt-paper-dialog','ytd-popup-container *[role="dialog"]','[role="dialog"]'];
              const dialogs=[...new Set(selectors.flatMap(s=>[...document.querySelectorAll(s)]))];
              const dialog=dialogs.find(el=>visible(el)&&pattern.test(el.textContent||''));
              if(!dialog)return;
              const candidates=['#confirm-button button','#confirm-button','.yt-spec-button-shape-next--call-to-action','yt-button-renderer.style-blue-text button'];
              let button=null;
              for(const selector of candidates){button=dialog.querySelector(selector);if(button&&visible(button))break;button=null;}
              if(!button)button=[...dialog.querySelectorAll('button')].filter(visible).at(-1);
              if(!button)return;
              lastClick=Date.now();button.click();
              setTimeout(()=>{try{if(!window.__foxNonStop?.enabled)return;const media=[...document.querySelectorAll('video,audio')].find(x=>x.paused&&!x.ended);if(media){const result=media.play();result?.catch?.(()=>{});}}catch{}},500);
            }catch{}
          };
          const schedule=()=>{if(!window.__foxNonStop?.enabled||timer)return;timer=setTimeout(()=>{timer=0;check();},250);};
          try{new MutationObserver(schedule).observe(document.documentElement,{childList:true,subtree:true});}catch{}
          setInterval(()=>{try{if(window.__foxNonStop?.enabled)check();}catch{}},5000);
          setInterval(()=>{try{if(window.__foxNonStop?.enabled && typeof window._lact==='number')window._lact=Date.now();}catch{}},60000);
          check();
        }catch{}
      })();
      """;
}

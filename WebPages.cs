using System;

namespace CallSignal {
 static class WebPages {
  const string Style=@"*{box-sizing:border-box}body{margin:0;background:#f4f5f7;color:#20242a;font:16px/1.5 'Segoe UI',Arial,sans-serif}
header{background:#fff;border-bottom:1px solid #dfe2e6}nav{max-width:880px;margin:auto;padding:14px 20px;display:flex;align-items:center;justify-content:space-between}
.brand{font-weight:700;font-size:21px;color:#20242a;text-decoration:none}.mark{color:#d82d19}.nav-actions{display:flex;align-items:center;gap:12px}.nav-actions>a{color:#a82112;text-decoration:none;font-weight:600}details{position:relative}summary{cursor:pointer;list-style:none;border:1px solid #c5c9cf;border-radius:8px;padding:8px 14px;background:white;font-weight:600}summary::-webkit-details-marker{display:none}
.menu{position:absolute;right:0;top:calc(100% + 6px);z-index:5;min-width:190px;background:white;border:1px solid #dfe2e6;border-radius:10px;padding:5px;box-shadow:0 6px 20px #0002}
.menu a{display:block;color:#20242a;text-decoration:none;padding:9px 12px;border-radius:6px}.menu a:hover,.menu a[aria-current=page]{background:#fcece9;color:#a82112}
main{max-width:720px;margin:32px auto;padding:0 20px 32px}h1{font-size:clamp(25px,5vw,36px);line-height:1.2;margin:0 0 10px}h2{font-size:20px;margin:0 0 6px}p{color:#515965;margin:0 0 16px}.card{background:white;border:1px solid #dfe2e6;border-radius:14px;padding:22px;margin-top:16px}
.links{display:grid;gap:12px;margin-top:22px}.links a{background:white;border:1px solid #dfe2e6;border-radius:12px;padding:16px 18px;text-decoration:none;color:#20242a}.links a:hover{border-color:#d82d19}.links p{margin:0}
label{display:block;font-weight:600;margin:12px 0 8px}textarea{width:100%;min-height:110px;resize:vertical;border:1px solid #abb1b9;border-radius:8px;padding:12px;font:inherit;color:inherit}
select,input[type=number]{width:100%;border:1px solid #abb1b9;border-radius:8px;padding:10px;font:inherit;color:inherit;background:white}
textarea:focus,summary:focus-visible,a:focus-visible,button:focus-visible{outline:2px solid #d82d19;outline-offset:2px}
button,.primary{display:inline-block;background:#d82d19;color:white;border:0;border-radius:8px;padding:12px 18px;font:600 16px 'Segoe UI',Arial,sans-serif;cursor:pointer;text-decoration:none}
button:hover,.primary:hover{background:#b92312}button{width:100%;margin-top:14px}button:disabled{opacity:.65}#status{margin:12px 0 0;min-height:24px;color:#285d39}#status.error{color:#a51b12}
ul{padding-left:22px;color:#515965}code{background:#e8eaed;padding:2px 5px;border-radius:4px}small{color:#515965}";
  static string Link(string path,string label,string current) {
   return "<a href='"+path+"'"+(path==current?" aria-current='page'":"")+">"+label+"</a>";
  }
  static string Option(string value,string label,string selected) {
   return "<option value='"+value+"'"+(value==selected?" selected":"")+">"+label+"</option>";
  }
  public static string Render(string path,int monitors,bool active,int port,SignalPreferences prefs) {
   string title,content;
   switch(path) {
    case "/":
     title="Startseite";
     content=@"<h1>CallSignal</h1><p>CallSignal-Installationen im lokalen Netzwerk verwalten.</p>
<div class='card'><h2>Installationen</h2><p>Wähle eine Installation zum Benennen oder Auslösen.</p>
<label for='peer'>Installation</label><select id='peer'></select>
<button id='refresh' type='button'>Installationen suchen</button>
<label for='peerName'>Name</label><input id='peerName' maxlength='48' style='width:100%;padding:10px;font:inherit'>
<button id='rename' type='button'>Namen speichern</button>
<form id='peerCall'><label for='peerReason'>Grund</label><textarea id='peerReason' maxlength='160' required></textarea>
<label for='peerPriority'>Priorität</label><select id='peerPriority'><option value='1'>1 · Dreieck, Text und Ton</option><option value='2'>2 · Nur Dreieck</option><option value='3'>3 · Windows-Benachrichtigung</option><option value='4'>4 · Dreieck und Text ohne Ton</option></select>
<button type='submit'>Signal an Installation senden</button></form><p id='status' role='status' aria-live='polite'></p></div>
<script>
const peer=document.getElementById('peer'),nameField=document.getElementById('peerName'),msg=document.getElementById('status');let entries=[];
function selectName(){const p=entries.find(x=>x.id===peer.value);nameField.value=p?p.name:'';}
peer.addEventListener('change',selectName);
async function loadPeers(){try{const old=peer.value;const r=await fetch('/peers',{cache:'no-store'});if(!r.ok)throw Error();const data=await r.json();entries=data.instances;peer.replaceChildren();for(const p of entries){const o=document.createElement('option');o.value=p.id;o.textContent=p.name+(p.id==='local'?' (dieser PC)':' · '+p.id);peer.appendChild(o);}if(entries.some(x=>x.id===old))peer.value=old;selectName();msg.textContent=data.discovery?'':'Netzwerksuche nicht verfügbar. Netzwerkzugriff reparieren.';}catch(e){msg.textContent='Installationen konnten nicht geladen werden.';}}
async function action(kind,fields){try{if(!peer.value)throw Error();const data=new URLSearchParams({id:peer.value,action:kind,...fields});const r=await fetch('/peers/action',{method:'POST',headers:{'X-CallSignal-Request':'1'},body:data});if(!r.ok)throw Error();msg.textContent=kind==='rename'?'Name gespeichert.':'Signal wurde ausgelöst.';if(kind==='rename'){const p=entries.find(x=>x.id===peer.value);if(p)p.name=fields.name;const o=peer.selectedOptions[0];if(o)o.textContent=fields.name+(peer.value==='local'?' (dieser PC)':' · '+peer.value);}}catch(e){msg.textContent='Vorgang fehlgeschlagen. Bitte Installation erneut suchen.';}}
document.getElementById('refresh').onclick=loadPeers;
document.getElementById('rename').onclick=()=>action('rename',{name:nameField.value});
document.getElementById('peerCall').onsubmit=e=>{e.preventDefault();action('call',{reason:document.getElementById('peerReason').value,priority:document.getElementById('peerPriority').value});};
loadPeers();
</script>
<div class='card'><h2>Signal auslösen</h2><p>Gib einen Grund ein, der am PC über dem Warndreieck angezeigt wird.</p><a class='primary' href='/signal'>Zum Signalformular</a></div>
<div class='links'><a href='/status'><h2>Status</h2><p>Informationen zur laufenden Anwendung.</p></a><a href='/hilfe'><h2>Hilfe</h2><p>Hinweise zur Bedienung und zum Netzwerkzugriff.</p></a></div>";
     break;
    case "/signal":
     title="Signal auslösen";
     content=@"<h1>Signal auslösen</h1><p>Der Grund erscheint auf allen Monitoren am PC.</p>
<div class='card'><form id='callForm' action='/call' method='post'><label for='reason'>Grund</label><textarea id='reason' name='reason' maxlength='160' placeholder='z. B. Hilfe am Empfang benötigt' required></textarea><small>Maximal 160 Zeichen</small>
<label for='priority'>Priorität</label><select id='priority' name='priority'><option value='1'>1 · Dreieck, Text und Ton</option><option value='2'>2 · Nur Dreieck</option><option value='3'>3 · Windows-Benachrichtigung</option><option value='4'>4 · Dreieck und Text ohne Ton</option></select>
<button id='send' type='submit'>Signal auslösen</button></form><p id='status' role='status' aria-live='polite'></p></div>
<script>document.getElementById('callForm').addEventListener('submit',async function(e){
e.preventDefault();const button=document.getElementById('send'),status=document.getElementById('status');
if(!document.getElementById('reason').value.trim()){status.className='error';status.textContent='Bitte einen Grund eingeben.';return;}
button.disabled=true;status.className='';status.textContent='';
try{const response=await fetch('/call',{method:'POST',body:new URLSearchParams(new FormData(this))});if(!response.ok)throw new Error();status.textContent='Signal wurde ausgelöst.';}
catch(err){status.className='error';status.textContent='Signal konnte nicht ausgelöst werden.';}finally{button.disabled=false;}});</script>";
     break;
    case "/einstellungen":
     title="Einstellungen";
     content="<h1>Einstellungen</h1><p>Diese Einstellungen gelten für die Anzeige und den Ton auf dem Windows-PC.</p><div class='card'><form id='preferences' action='/settings' method='post'>"+
      "<label for='fontSize'>Schriftgröße der Sprechblase (10–24 pt)</label><input id='fontSize' name='fontSize' type='number' min='10' max='24' value='"+prefs.FontSize+"' required>"+
      "<label for='tone'>Signalton bei Priorität 1</label><select id='tone' name='tone'>"+Option("standard","Standardton",prefs.Tone)+Option("kurz","Kurzer Ton",prefs.Tone)+Option("glocke","Glocke",prefs.Tone)+Option("custom","Eigener Ton",prefs.Tone)+"</select>"+
      "<label for='frequency'>Frequenz für eigenen Ton (250–2000 Hz)</label><input id='frequency' name='frequency' type='number' min='250' max='2000' value='"+prefs.Frequency+"' required>"+
      "<label for='duration'>Dauer für eigenen Ton (1–5 Sekunden)</label><input id='duration' name='duration' type='number' min='1' max='5' value='"+prefs.Duration+"' required>"+
      "<button type='button' id='preview'>Ton am PC testen</button><button type='submit'>Einstellungen speichern</button></form><p id='status' role='status' aria-live='polite'></p></div>"+
      @"<script>const form=document.getElementById('preferences'),status=document.getElementById('status');
async function submitSettings(path,success){if(!form.reportValidity())return;status.className='';status.textContent='';
try{const r=await fetch(path,{method:'POST',body:new URLSearchParams(new FormData(form))});if(!r.ok)throw new Error();status.textContent=success;}
catch(e){status.className='error';status.textContent='Vorgang fehlgeschlagen.';}}
form.addEventListener('submit',e=>{e.preventDefault();submitSettings('/settings','Einstellungen gespeichert.');});
document.getElementById('preview').addEventListener('click',()=>submitSettings('/settings/test-tone','Ton am PC abgespielt.'));</script>";
     break;
    case "/status":
     title="Status";
     content="<h1>Status</h1><p>Informationen zu dieser CallSignal-Instanz.</p><div class='card'><h2>Webdienst erreichbar</h2><ul><li>Version: "+CallSignalBuild.Version+"</li><li>Monitore beim Start oder bei der letzten Anzeigeänderung: "+monitors+"</li><li>HTTP-Port: "+port+"</li><li>Signal: "+(active?"Aktiv":"Geschlossen")+"</li></ul></div>";
     break;
    case "/hilfe":
     title="Hilfe";
     content=@"<h1>Hilfe</h1><div class='card'><h2>Signal bedienen</h2><p>Öffne das Signalformular und gib einen Grund ein. Das Dreieck blinkt am PC und der Signalton wird abgespielt.</p><p>Ziehe das Symbol mit der Maus an die gewünschte Stelle. Ein Klick schließt alle Anzeigen.</p><a class='primary' href='/signal'>Zum Signalformular</a></div>
<div class='card'><h2>Vom Handy zugreifen</h2><p>Verbinde das Handy mit demselben lokalen Netzwerk wie den PC. Öffne im Browser die lokale IP-Adresse des PCs. Die Windows-Firewall muss den gewählten Port im privaten Netzwerk erlauben.</p><p>Die Seite hat keine Anmeldung. Verwende sie nur in einem vertrauenswürdigen Netzwerk.</p></div>";
     break;
    default: return null;
   }
   return "<!doctype html><html lang='de'><head><meta charset='utf-8'><meta name='viewport' content='width=device-width, initial-scale=1'><title>"+title+" · CallSignal</title><style>"+Style+"</style></head><body><header><nav aria-label='Hauptnavigation'><a class='brand' href='/'><span class='mark'>▲</span> CallSignal</a><div class='nav-actions'>"+Link("/einstellungen","Einstellungen",path)+"<details><summary>Menü ▾</summary><div class='menu'>"+Link("/","Startseite",path)+Link("/signal","Signal auslösen",path)+Link("/status","Status",path)+Link("/hilfe","Hilfe",path)+"</div></details></div></nav></header><main>"+content+"</main></body></html>";
  }
 }
}

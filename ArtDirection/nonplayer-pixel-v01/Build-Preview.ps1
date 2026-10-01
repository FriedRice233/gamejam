$ErrorActionPreference='Stop'
$mapping=Get-Content -LiteralPath "$PSScriptRoot\atlas-mapping.json" -Raw | ConvertFrom-Json
$manifest=Get-Content -LiteralPath "$PSScriptRoot\replacement-manifest.json" -Raw | ConvertFrom-Json
$data=@($manifest | ForEach-Object {
  $entry=$_;$m=$mapping | Where-Object Path -eq $entry.Path
  $frames=@($m.Frames | Sort-Object {[int]([regex]::Match($_.Name,'_(\d+)$').Groups[1].Value)})
  [pscustomobject]@{name=$entry.Name;src=($entry.Atlas -replace '\\','/');frames=$frames;count=$frames.Count;stride=$(if($entry.Name -in @('2.0','Neel')){3}else{5})}
}) | ConvertTo-Json -Depth 7 -Compress
$html=@'
<!doctype html><html lang="zh-CN"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>非主角像素素材预览</title><style>
*{box-sizing:border-box}body{margin:0;background:#071d2a;color:#e6f5e8;font:16px system-ui,sans-serif;padding:28px}main{max-width:1240px;margin:auto}h1{font-size:28px;margin:0 0 12px}p{color:#9ebdbf}button,select{background:#204654;color:inherit;border:1px solid #527982;border-radius:6px;padding:9px 16px;font:inherit}header{display:flex;gap:20px;justify-content:space-between;align-items:center;margin-bottom:24px}.grid{display:grid;grid-template-columns:repeat(3,minmax(220px,1fr));gap:18px}article{background:#133947;border:1px solid #2d5360;border-radius:10px;overflow:hidden}canvas{width:100%;height:225px;display:block;image-rendering:pixelated}.info{padding:0 18px 18px}h2{font-size:20px;margin:6px 0 12px}.foot{font-size:13px;color:#9ebdbf;margin-top:12px}@media(max-width:820px){.grid{grid-template-columns:repeat(2,1fr)}}@media(max-width:540px){.grid{grid-template-columns:1fr}header{display:block}}
</style><main><header><div><h1>非主角像素素材</h1><p>8 种鱼 + 1 种螃蟹 · 主角 Melvin 保留 · 共 230 帧</p></div><button id="toggle">暂停动画</button></header><div class="grid" id="grid"></div><p>Pakora 的图片已换成螃蟹，继续使用原有移动、动画时序和碰撞。此页面直接播放交付图集中的帧。</p></main><script>
const data=__DATA__;let playing=true;let elapsed=0,last=performance.now();
const labels=['向右','向左','右上','左上','右下','左下','出生转左','出生转右','出生'];
const cards=data.map(d=>{const el=document.createElement('article'),canvas=document.createElement('canvas');canvas.width=700;canvas.height=450;el.append(canvas);const info=document.createElement('div');info.className='info';const title=document.createElement('h2');title.textContent=d.name==='Pakora-Crab'?'螃蟹（替代 Pakora）':d.name;info.append(title);const select=document.createElement('select');const groups=d.name==='Burg'?6:d.name==='Funguy'?1:Math.ceil(d.count/d.stride);for(let i=0;i<groups;i++){const o=document.createElement('option');o.value=i;o.textContent=d.name==='2.0'?(i===0?'向左':'向右'):labels[i];select.append(o)}info.append(select);const foot=document.createElement('div');foot.className='foot';foot.textContent=d.count+' 帧 · 透明 PNG';info.append(foot);el.append(info);document.getElementById('grid').append(el);const image=new Image();image.src=d.src;return{d,canvas,select,image}});
document.getElementById('toggle').onclick=()=>{playing=!playing;document.getElementById('toggle').textContent=playing?'暂停动画':'播放动画'};
function tick(now){if(playing)elapsed+=now-last;last=now;for(const c of cards){if(!c.image.complete||!c.image.naturalWidth)continue;const group=Number(c.select.value);const f=c.d.frames[group*c.d.stride+Math.floor(elapsed/160)%c.d.stride];if(!f)continue;const ctx=c.canvas.getContext('2d');ctx.clearRect(0,0,700,450);ctx.imageSmoothingEnabled=false;const s=Math.min(570/f.Width,390/f.Height);ctx.drawImage(c.image,f.X,f.Y,f.Width,f.Height,(700-f.Width*s)/2,(450-f.Height*s)/2,f.Width*s,f.Height*s)}requestAnimationFrame(tick)}requestAnimationFrame(tick);
</script></html>
'@
$html.Replace('__DATA__',$data) | Set-Content -LiteralPath "$PSScriptRoot\preview.html" -Encoding UTF8

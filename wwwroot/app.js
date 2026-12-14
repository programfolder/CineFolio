/* 本地电影管理器 前端逻辑 */
'use strict';

const $ = s => document.querySelector(s);
const $$ = s => [...document.querySelectorAll(s)];
const send = obj => window.chrome?.webview?.postMessage(obj);
const esc = s => String(s ?? '').replace(/[&<>"']/g, c => ({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
function toast(t){const e=$('#toast');e.textContent=t;e.classList.add('show');setTimeout(()=>e.classList.remove('show'),1800)}

/* ---------- 分类词典 ---------- */
const GENRES = ['喜剧','动作','爱情','科幻','奇幻','悬疑','恐怖','战争','犯罪','惊悚','剧情','传记','历史','纪录','儿童片','剧集'];
const REGIONS = ['印度电影','国产电影','欧美电影','日韩电影'];
const KW = {
  '喜剧':['喜剧','搞笑','爆笑','大话','疯狂','囧','开心','脱口','小品','相声','欢乐','恶搞','喜剧片','comedy','funny','大话西游','功夫足球','国产凌凌漆','喜剧之王'],
  '动作':['动作','拳','功夫','武打','武侠','枪战','刺杀','谍','速度与激情','碟中谍','007','变形金刚','特种兵','反恐','格斗','杀手','追击','action','拳击','暴力','猎杀','铁血','敢死','火线','爆破'],
  '爱情':['爱情','恋爱','恋人','爱人','情书','初恋','约会','婚姻','婚礼','浪漫','心动','爱恋','love','romance','romantic','爱情片','恋恋','情缘','真爱'],
  '科幻':['科幻','星球','星际','太空','机器人','人工智能','未来','异形','黑客帝国','星球大战','星际迷航','时间机器','火星','变异','超能力','赛博','scifi','sci-fi','机械公敌','银翼杀手','终结者','侏罗纪','哥斯拉','环太平洋','明日边缘','月球','源代码','黑洞'],
  '奇幻':['奇幻','魔法','哈利波特','指环王','魔戒','童话','神话','精灵','龙','纳尼亚','冰雪','灰姑娘','阿拉丁','怪物','神兽','fantasy','加勒比海盗','冰雪奇缘','权力的游戏','木乃伊'],
  '悬疑':['悬疑','推理','侦探','福尔摩斯','柯南','谜','失踪','密室','谋杀','破案','疑云','真凶','反转','烧脑','mystery','禁闭岛','七宗罪','盗梦空间','看不见的客人','记忆碎片','致命魔术'],
  '恐怖':['恐怖','惊魂','咒','鬼','僵尸','丧尸','招魂','午夜','凶','怨','异度','猛鬼','驱魔','horror','恐怖片','电锯惊魂','贞子','昆池岩'],
  '战争':['战争','战场','士兵','部队','诺曼底','拯救大兵','二战','战役','军队','空战','海战','战俘','war','敦刻尔克','血战钢锯岭','长津湖','坦克','上甘岭'],
  '犯罪':['犯罪','罪案','凶杀','谋杀','杀人','黑帮','警匪','劫案','抢劫','盗窃','诈骗','绑架','毒贩','缉毒','追凶','反黑','罪犯','越狱','crime','教父','无间道','盗火线','好家伙'],
  '惊悚':['惊悚','追杀','逃亡','生死','狙击','暗杀','极限','危机','惊爆','谍影','谍战','威胁','连环','thriller','惊悚片','保持缄默'],
  '剧情':['剧情','人生','岁月','守望','活着','平凡','温情','成长','亲情','励志','梦想','告别','时光','drama','剧情片','阿甘正传','肖申克','绿里奇迹'],
  '传记':['传记','自传','传奇','乔布斯','拳王','国王','女王','总统','人物志','biography','传记片'],
  '历史':['历史','王朝','帝国','古代','三国','秦始皇','宫廷','史诗','history','历史片','大唐','大宋','大明','大清','唐朝','宋朝','明朝','清朝','罗马','埃及','金字塔'],
  '纪录':['纪录','纪录片','探索','国家地理','bbc','cctv','自然','宇宙','地球','动物世界','世界遗产','人文','发现','documentary','nature'],
  '儿童片':['儿童','少儿','动画','卡通','动漫','亲子','童话','宝宝','小孩','迪士尼','皮克斯','宫崎骏','children','儿童片','哆啦a梦','芭比','海绵宝宝','小猪佩奇','汪汪队','天线宝宝','喜羊羊','熊出没','猫和老鼠','蜡笔小新'],
  '剧集':['剧集','连续剧','第1季','第2季','第3季','第一季','第二季','第三季','season','全1集','全10集','全20集','episode']
};
const REGION_KW = {
  '印度电影':['印度','bollywood','宝莱坞','印地','indian','印度语'],
  '国产电影':['国粤','国语','国产','华语','中字','内地','大陆','港片','台片','粤语'],
  '欧美电影':['欧美','欧洲','美国','好莱坞','英语','法语','德语','意大利','西班牙','英剧','法剧','德剧','俄语','美剧'],
  '日韩电影':['日本','韩国','日剧','韩剧','日语','韩语','日影','韩影','japan','japanese','korea','korean']
};

function inferCats(m){
  const hay = [m.title, m.title_en, m.file_name, ...(m.aliases||[])].join(' ').toLowerCase();
  const out = [];
  for(const [g,words] of Object.entries(KW))
    if(words.some(w => hay.includes(String(w).toLowerCase()))) out.push(g);
  for(const [r,words] of Object.entries(REGION_KW))
    if(words.some(w => hay.includes(String(w).toLowerCase()))) out.push(r);
  if(/\bs?\d{1,2}e\d{1,2}\b|\b\d{1,2}x\d{2}\b/.test(hay) && !out.includes('剧集')) out.push('剧集');
  return [...new Set(out)];
}

/* ---------- 状态 ---------- */
let MOVIES = window.MOVIES || [];
let curCat = '__all', curFavOnly = false, keyword = '', searchScope = '片名', sortBy = 'mtime', sortAsc = false;
let favTop = false, view = 'list', modalId = null;
const collator = new Intl.Collator('zh-CN', {numeric:true, sensitivity:'base'});

function catsOf(m){ return Array.isArray(m.category) ? m.category : (m.category ? [m.category] : []); }
function setCats(m, arr){ m.category = arr; }
function posterUrl(m){
  if(m.poster && String(m.poster).startsWith('media.local')) return 'http://' + m.poster;
  if(m.poster_local) return 'http://media.local/posters/' + encodeURIComponent(m.poster_local);
  return null;
}
function posterHTML(m){
  const u = posterUrl(m);
  if(u) return `<img src="${esc(u)}" alt="" loading="lazy" onerror="this.style.display='none';this.nextElementSibling.style.display='flex'"><div class="ph" style="display:none">${esc(m.title)}</div>`;
  return `<div class="ph">${esc(m.title)}</div>`;
}
function firstActor(m){
  const a = m.actors;
  if(Array.isArray(a)) return a.length ? (typeof a[0]==='string'?a[0]:(a[0].name||'')) : '';
  return a || '';
}
function sortVal(m){
  switch(sortBy){
    case 'title': return m.title || '';
    case 'year':
    case 'release_date': return m.release_date || m.year || '0000';
    case 'mtime': return m.mtime || '';
    case 'director': return m.director || '　';
    case 'actors': return firstActor(m) || '　';
    case 'size': return m.size || 0;
    default: return '';
  }
}

/* ---------- 导航 ---------- */
function renderNavCounts(){
  const counts = {__all:0,__fav:0,__uncat:0};
  const gc = {};
  for(const m of MOVIES){
    counts.__all++;
    if(m.favorite) counts.__fav++;
    const cs = catsOf(m);
    if(!cs.length) counts.__uncat++;
    for(const c of cs) gc[c]=(gc[c]||0)+1;
  }
  const set=(id,v)=>{const e=document.getElementById(id);if(e)e.textContent=v;};
  set('cnt-all',counts.__all); set('cnt-fav',counts.__fav); set('cnt-uncat',counts.__uncat);
  GENRES.forEach(g=>set('cnt-'+g,gc[g]||0));
  REGIONS.forEach(r=>set('cnt-'+r,rcSafe(gc,r)));
}
function rcSafe(gc,r){return gc[r]||0;}

const CAT_ICON = {'__all':'all','__fav':'fav','__uncat':'uncat','喜剧':'comedy','动作':'action','爱情':'romance','科幻':'scifi','奇幻':'fantasy','悬疑':'mystery','恐怖':'horror','战争':'war','犯罪':'thriller','惊悚':'thriller','剧情':'drama','传记':'biography','历史':'history','纪录':'documentary','儿童片':'fantasy','剧集':'drama','印度电影':'india','国产电影':'china','欧美电影':'europe','日韩电影':'all'};
function iconHTML(cat){ return `<img class="caticon" src="icons/png/${CAT_ICON[cat]||'all'}.png" alt="">`; }
function buildNav(){
  $('#genre-nav').innerHTML = GENRES.map(g =>
    `<div class="nav-item" data-cat="${g}">${iconHTML(g)}${g}<span class="cnt" id="cnt-${g}">0</span></div>`).join('');
  $('#region-nav').innerHTML = REGIONS.map(r =>
    `<div class="nav-item" data-cat="${r}">${iconHTML(r)}${r}<span class="cnt" id="cnt-${r}">0</span></div>`).join('');
  // 概览分类也换成图标
  $$('.nav-item[data-cat="__all"] .ni, .nav-item[data-cat="__fav"] .ni, .nav-item[data-cat="__uncat"] .ni').forEach((el,i)=>{
    const key = ['__all','__fav','__uncat'][i];
    el.outerHTML = iconHTML(key);
  });
  $$('.nav-item').forEach(el=>el.addEventListener('click',()=>{
    $$('.nav-item').forEach(x=>x.classList.remove('on'));
    el.classList.add('on');
    curCat=el.dataset.cat;
    const names={'__all':'全部影片','__fav':'个人收藏','__uncat':'未分类'};
    $('#cur-cat').textContent = names[curCat] || curCat;
    render();
  }));
}

/* ---------- 筛选 + 排序 ---------- */
function filtered(){
  let list = MOVIES.filter(m=>{
    if(curCat==='__fav' && !m.favorite) return false;
    if(curCat==='__uncat' && catsOf(m).length) return false;
    if(GENRES.includes(curCat)||REGIONS.includes(curCat)) if(!catsOf(m).includes(curCat)) return false;
    if(curFavOnly && !m.favorite) return false;
    if(keyword){
      const kw=keyword.toLowerCase();
      let ok;
      if(searchScope==='演员') ok=(m.actors||m.cast||[]).some(a=>(typeof a==='string'?a:(a&&a.name)||'').toLowerCase().includes(kw));
      else if(searchScope==='导演') ok=(m.director||'').toLowerCase().includes(kw);
      else if(searchScope==='简介') ok=(m.overview||'').toLowerCase().includes(kw);
      else if(searchScope==='全域') ok=[m.title,m.title_en,m.file_name,m.director,m.overview,...(m.actors||m.cast||[]).map(a=>typeof a==='string'?a:(a&&a.name)||''),...(m.aliases||[])].join(' ').toLowerCase().includes(kw);
      else ok=[m.title,m.title_en,...(m.aliases||[])].join(' ').toLowerCase().includes(kw);
      if(!ok) return false;
    }
    return true;
  });
  // 收藏置顶：先按收藏分组，再组内排序
  if(favTop) list.sort((a,b)=> (b.favorite?1:0)-(a.favorite?1:0));
  const sign = sortAsc ? 1 : -1;
  list.sort((a,b)=>{
    // 收藏置顶时，同一收藏组内才比较排序字段
    if(favTop && !!a.favorite !== !!b.favorite) return 0;
    const x=sortVal(a), y=sortVal(b);
    let r;
    if(sortBy==='size') r = (x-y);
    else if(sortBy==='mtime'||sortBy==='year'||sortBy==='release_date') r = String(x).localeCompare(String(y));
    else r = collator.compare(String(x), String(y)); // 片名/导演/演员 按拼音
    return r*sign;
  });
  return list;
}

/* ---------- 渲染 ---------- */
function render(keepScroll){
  renderNavCounts();
  const list = filtered();
  $('#cur-count').textContent = '共 '+list.length+' 部';
  $('#empty').style.display = list.length ? 'none' : 'block';
  if(view==='grid') renderGrid(list, keepScroll); else renderList(list);
  updateArrows();
}
/* ---------- 卡片墙虚拟滚动：只渲染可见行 + 上下各 1 行缓冲 ---------- */
const CARD_H = 418;          // 卡片固定高度（海报225 + 信息区191 + 边框2），与 CSS 一致，保证虚拟滚动行距准确
const ROW_GAP = 16;          // 行间距，与 CSS gap 一致
const ROW_H = CARD_H + ROW_GAP;
let _gridData = [];          // 当前筛选后的全部卡片数据
let _gridCols = 1;           // 每行张数
let _gridPaintedKey = '';    // 上次绘制的可见区间标记，避免滚动时无谓重绘
let _gridBound = false;

function cardHTML(m){
  const catTags = catsOf(m).map(c=>`<span class="ctag">${esc(c)}</span>`).join('');
  const sizeMB = m.size ? (m.size/1048576).toFixed(0)+'MB' : '';
  return `<div class="card" onclick="openDetail('${esc(m.id)}')">
    <div class="poster">${posterHTML(m)}
      ${m.favorite?'<div class="fav">⭐</div>':''}
      ${m.year?`<div class="year-tag">${esc(m.year)}</div>`:''}
    </div>
    <div class="card-info">
      <div class="card-title" title="${esc(m.title)}">${esc(m.title)}</div>
      <div class="card-meta">${esc(sizeMB)} ${m.ext?('· '+esc(m.ext.toUpperCase())):''}</div>
      ${catTags?`<div class="card-tags">${catTags}</div>`:''}
      <div class="card-ops" onclick="event.stopPropagation()">
        <button class="play" onclick="play('${esc(m.id)}')">▶ 播放</button>
        <button onclick="fav('${esc(m.id)}')">${m.favorite?'★取消':'☆收藏'}</button>
      </div>
    </div>
  </div>`;
}

function renderGrid(list, keepScroll){
  const prevScroll = $('#grid').scrollTop;   // 记住当前滚动位置
  _gridData = list || [];
  const grid = $('#grid');
  // 首次：建立占位条 + 卡片窗两个子元素，并绑定一次滚动事件
  if(!_gridBound){
    grid.insertAdjacentHTML('beforeend', '<div id="grid-spacer"></div><div id="grid-window"></div>');
    grid.addEventListener('scroll', paintGridWindow, {passive:true});
    window.addEventListener('resize', ()=>{ if(view==='grid') renderGrid(_gridData, true); });
    _gridBound = true;
  }
  // 根据容器宽度算每行张数：CSS 用 minmax(190px,1fr) + 16px gap，左右 padding 各 20px
  const innerW = Math.max(190, grid.clientWidth - 40);
  _gridCols = Math.max(1, Math.floor((innerW + ROW_GAP) / (190 + ROW_GAP)));
  const rows = Math.ceil(_gridData.length / _gridCols);
  $('#grid-spacer').style.height = (rows > 0 ? rows*ROW_H - ROW_GAP : 0) + 'px';
  _gridPaintedKey = '';        // 数据变了，强制重绘
  // 仅当筛选条件真正变化时才回到顶部；详情里改分类/收藏等数据更新时保留原滚动位置，卡片不动
  if(!keepScroll) grid.scrollTop = 0;
  else grid.scrollTop = prevScroll;
  paintGridWindow();
}

function paintGridWindow(){
  if(view!=='grid') return;
  const grid = $('#grid'), win = $('#grid-window');
  if(!win) return;
  const rows = Math.ceil(_gridData.length / _gridCols);
  if(rows===0){ win.innerHTML=''; _gridPaintedKey=''; return; }
  const firstRow = Math.max(0, Math.floor(grid.scrollTop / ROW_H) - 1);   // 多渲上一行
  const visible  = Math.ceil(grid.clientHeight / ROW_H) + 3;              // 可见行 + 缓冲
  const lastRow  = Math.min(rows, firstRow + visible);
  const key = firstRow + ':' + lastRow + ':' + _gridCols;
  if(key===_gridPaintedKey) return;                                       // 区间未变，跳过
  _gridPaintedKey = key;
  const start = firstRow * _gridCols, end = Math.min(_gridData.length, lastRow * _gridCols);
  win.style.transform = 'translateY(' + (firstRow*ROW_H) + 'px)';
  win.innerHTML = _gridData.slice(start, end).map(cardHTML).join('');
}
function renderList(list){
  $('#list').innerHTML = list.map(m=>{
    const rel = m.release_date || m.year || '';
    return `<div class="lrow ${m.favorite?'fav-row':''}" onclick="openDetail('${esc(m.id)}')">
      <div class="ltitle" title="${esc(m.title)}">${m.favorite?'<span class="lstar">★</span>':''}${esc(m.title)}</div>
      <div class="lcell">${esc(rel)}</div>
      <div class="lcell">${esc(m.mtime||'')}</div>
      <div class="lcell">${esc(m.director||'—')}</div>
      <div class="lcell" title="${esc(firstActor(m))}">${esc(firstActor(m)||'—')}</div>
      <div class="lcell">${m.size?(m.size/1048576).toFixed(0)+'MB':''}</div>
      <div class="lops" onclick="event.stopPropagation()">
        <button class="play" onclick="play('${esc(m.id)}')">播放</button>
        <button onclick="fav('${esc(m.id)}')">${m.favorite?'★':'☆'}</button>
      </div>
    </div>`;
  }).join('');
}
function updateArrows(){
  $$('.lh-cell[data-sort]').forEach(el=>{
    el.classList.toggle('sorted', el.dataset.sort===sortBy);
    const arrow = el.querySelector('.arrow');
    if(arrow) arrow.textContent = el.dataset.sort===sortBy ? (sortAsc?'▲':'▼') : '';
  });
}

/* ---------- 弹窗 ---------- */
/* 卡片墙点击影片：统一走原生详情弹窗，与列表式详情窗保持一致 */
function openDetail(id){ send({action:'openDetail',id:id}); }

function openModal(id){
  const m = MOVIES.find(x=>x.id===id); if(!m) return;
  modalId = id;
  const cs = catsOf(m);
  const allCats = [...GENRES,...REGIONS];
  const pills = allCats.map(c=>`<span class="cat-pill ${cs.includes(c)?'on':''}" onclick="toggleCat('${esc(id)}','${c}',this)">${c}</span>`).join('');
  const casts = (m.cast||[]).map(p=>{
    const nm = p.name || '';
    const role = p.character ? `<span class="role">饰 ${esc(p.character)}</span>` : '';
    return p.link ? `<span class="person" onclick="openLink('${esc(p.link)}')">🔗 ${esc(nm)} ${role}</span>`
                  : `<span class="person">${esc(nm)} ${role}</span>`;
  }).join('');
  const crew = (m.crew||[]).map(p=>
    `<span class="person" ${p.link?`onclick="openLink('${esc(p.link)}')"`:''}>${p.link?'🔗 ':''}${esc(p.name)}<span class="role"> ${esc(p.job||'')}</span></span>`).join('');
  const overview = m.overview
    ? `<div class="m-overview">${esc(m.overview)}</div>`
    : `<div class="no-data">暂无简介（配置 TMDB 或运行资料补全脚本后显示）</div>`;
  const directorHtml = m.director
    ? `<div class="field-row"><label>导演</label><div style="flex:1">${esc(m.director)}</div></div>` : '';
  const actorNames = (Array.isArray(m.actors) ? m.actors.slice(0,5) : []).map(a => typeof a === 'string' ? a : (a.name || ''));
  const actorsHtml = actorNames.length
    ? `<div class="field-row"><label>主演</label><div style="flex:1">${esc(actorNames.join(' / '))}</div></div>` : '';

  $('#modal-body').innerHTML = `
    <div class="m-head">
      <div class="m-poster">${posterHTML(m)}</div>
      <div class="m-info">
        <div class="m-title-line"><span class="m-title" id="m-title-text">${esc(m.title)}</span><button class="rename-btn" onclick="startRename('${esc(m.id)}')" title="修改显示片名（不改动文件名）">✏️ 重命名</button></div>
        <div class="m-sub">${m.year?esc(m.year)+' · ':''}${esc(m.title_en||'')} ${m.size?('· '+(m.size/1048576).toFixed(0)+'MB'):''}</div>
        <div class="m-ops">
          <button class="primary" onclick="play('${esc(m.id)}')">▶ 播放</button>
          <button onclick="fav('${esc(m.id)}')">${m.favorite?'★ 已收藏':'☆ 收藏'}</button>
          <button onclick="openFolder('${esc(m.id)}')">📂 打开所在文件夹</button>
          <button class="danger" onclick="del('${esc(m.id)}')">🗑 删除到回收站</button>
        </div>
        ${directorHtml}${actorsHtml}
        <div class="field-row" style="margin-top:12px"><label>文件名</label><div style="flex:1;font-size:12px;color:var(--sub);word-break:break-all">${esc(m.file_name)}</div></div>
        <div class="field-row"><label>路径</label><div style="flex:1;font-size:12px;color:var(--sub);word-break:break-all">${esc(m.rel_path)}</div></div>
      </div>
    </div>
    <div class="m-section"><h3>分类（点击切换）</h3><div class="cat-pills">${pills}</div></div>
    <div class="m-section"><h3>简介</h3>${overview}</div>
    <div class="m-section"><h3>演职员</h3>
      ${casts||crew ? `<div class="m-cast">${casts}${crew}</div>` : '<div class="no-data">暂无演职员信息（运行资料补全脚本后显示，点击姓名可打开人物页）</div>'}
    </div>`;
  $('#modal').style.display='flex';
}
function closeModal(){ $('#modal').style.display='none'; modalId=null; }

/* ---------- 操作 ---------- */
function play(id){ send({action:'play',id}); toast('已调起播放器'); }
function openFolder(id){ send({action:'openFolder',id}); }
function openLink(url){ send({action:'openLink',url}); }
function del(id){ if(confirm('确定把这部影片移到回收站吗？（可恢复）')) send({action:'delete',id}); }
function fav(id){
  const m=MOVIES.find(x=>x.id===id); if(!m)return;
  m.favorite=!m.favorite;
  send({action:'setField',id,field:'favorite',value:m.favorite});
  render();
  if(modalId===id) openModal(id);
}
function toggleCat(id,c,el){
  const m=MOVIES.find(x=>x.id===id); if(!m)return;
  const cs=catsOf(m); const i=cs.indexOf(c);
  if(i>=0) cs.splice(i,1); else cs.push(c);
  setCats(m,cs); el.classList.toggle('on');
  send({action:'setField',id,field:'category',value:cs});
  render();
}
/* 重命名：只改显示片名，不改磁盘文件名 */
function startRename(id){
  const m=MOVIES.find(x=>x.id===id); if(!m)return;
  const wrap=$('#m-title-text'); if(!wrap)return;
  wrap.innerHTML=`<input id="rename-input" class="rename-input" value="${esc(m.title)}"><span class="rename-actions"><button class="rename-ok" onclick="saveRename('${esc(id)}')">保存</button><button onclick="closeModal()">取消</button></span>`;
  const inp=$('#rename-input'); inp.focus(); inp.select();
  inp.addEventListener('keydown',e=>{
    if(e.key==='Enter'){e.preventDefault();saveRename(id);}
    else if(e.key==='Escape'){e.preventDefault();closeModal();}
  });
}
function saveRename(id){
  const m=MOVIES.find(x=>x.id===id); if(!m)return;
  const inp=$('#rename-input'); if(!inp)return;
  const v=inp.value.trim();
  if(!v){toast('片名不能为空');return;}
  if(v===m.title){closeModal();return;}
  const old=m.title;
  m.title=v; m.manual_title=v;
  // 通知 C# 持久化（manual_title 会同步写 title）
  send({action:'setField',id,field:'manual_title',value:v});
  render();
  openModal(id);
  toast('已改名：'+old+' → '+v);
}

/* C# 回调 */
window.onDeleted=function(id){
  const i=MOVIES.findIndex(x=>x.id===id);
  if(i>=0) MOVIES.splice(i,1);
  closeModal(); render(); toast('已移到回收站');
};
window.onConfig=function(){};

/* ---------- 由原生主窗口同步筛选状态（嵌入卡片模式：隐藏自带顶栏/分类栏，只用原生那一行） ---------- */
let _lastNativeStateKey = null;   // 上一次原生推送的筛选状态签名，用于判断是否需要回顶
let _dataVersion = window.CFG?.dataVersion || 0;   // 当前内存数据版本

// 原生改了影片数据（分类/收藏/重命名/删除等）后会重写 data.js 并推新版本号；
// 网页只在页面加载时读入一次 data.js，所以这里必须主动重新加载，否则卡片仍显示旧数据。
async function reloadMoviesData(ver){
  try{
    const r = await fetch('data.js?v=' + ver + '_' + Date.now(), {cache:'no-store'});
    const txt = await r.text();
    const marker = ';\nwindow.CFG=';
    const k = txt.indexOf(marker);
    if(k <= 0) return false;
    const moviesJson = txt.slice('window.MOVIES='.length, k);
    const cfgJson = txt.slice(k + marker.length).replace(/;\s*$/, '');
    const parsed = JSON.parse(moviesJson);
    if(!Array.isArray(parsed)) return false;
    MOVIES = parsed;
    window.MOVIES = parsed;
    try{ window.CFG = JSON.parse(cfgJson); }catch(e){}
    _dataVersion = window.CFG?.dataVersion || ver;
    return true;
  }catch(e){ return false; }
}

window.applyNativeState = function(s){
  if(!s) return;
  const cat = s.cat || '__all', kw = s.keyword || '', scope = s.scope || '片名';
  const fav = !!s.favTop, sort = s.sortBy || 'title', asc = s.sortAsc !== false;
  // 筛选条件未变（只是某部影片的分类/收藏等数据变了）→ 保留滚动位置，卡片不移动
  const key = [cat, kw, scope, fav, sort, asc].join('|');
  const keepScroll = (_lastNativeStateKey === key);
  _lastNativeStateKey = key;
  curCat     = cat;
  keyword    = kw;
  searchScope= scope;
  favTop     = fav;
  sortBy     = sort;
  sortAsc    = asc;
  view       = 'grid';   // 嵌入模式固定显示卡片
  applyView();
  // 数据版本变了 → 先重新加载 data.js 再渲染，保证分类等改动立即反映到卡片
  const ver = s.dataVersion || 0;
  if(ver && ver !== _dataVersion){
    reloadMoviesData(ver).then(()=>render(keepScroll));
  }else{
    render(keepScroll);
  }
};

/* ---------- 启动绑定 ---------- */
function applyView(){
  $$('.view-switch button').forEach(b=>b.classList.toggle('on', b.dataset.view===view));
  $('#grid').style.display = view==='grid'?'':'none';
  $('#list').style.display = view==='list'?'':'none';
  $('#list-head').style.display = view==='list'?'grid':'none';
}
function bind(){
  $('#q').addEventListener('input',e=>{ keyword=e.target.value.trim(); render(); });
  $('#scope').addEventListener('change',e=>{
    searchScope=e.target.value;
    $('#q').placeholder=searchScope==='全域'?'搜索全部字段…':('搜索'+searchScope+'…');
    render();
  });
  $('#fav-top').addEventListener('change',e=>{ favTop=e.target.checked; render(); });
  $$('.view-switch button').forEach(b=>b.addEventListener('click',()=>{
    view=b.dataset.view;
    applyView();
    render();
  }));
  $$('.lh-cell[data-sort]').forEach(el=>el.addEventListener('click',()=>{
    const s=el.dataset.sort;
    if(sortBy===s) sortAsc=!sortAsc;
    else { sortBy=s; sortAsc = (s==='size'||s==='mtime')?false:true; }
    render();
  }));
  $('#btn-config-cat').addEventListener('click',()=>{
    let n=0;
    for(const m of MOVIES){
      if(catsOf(m).length) continue;
      const c=inferCats(m);
      if(c.length){ setCats(m,c); send({action:'setField',id:m.id,field:'category',value:c}); n++; }
    }
    render(); toast('已为 '+n+' 部未分类影片推断分类');
  });
  $('#btn-set-pot').addEventListener('click',()=>{
    const p=prompt('输入 PotPlayer.exe 完整路径：', window.CFG?.potplayer||'');
    if(p) send({action:'setPotPlayer',path:p});
  });
}

$('#pot-tip').textContent = window.CFG?.potplayerFound ? '✅ 播放器已就绪' : '⚠️ 未找到播放器，将用系统默认';
buildNav();
bind();
applyView();
render();

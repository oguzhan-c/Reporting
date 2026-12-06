// fake-dom.js: testler için küçük sahte DOM (tarayıcı ve paket gerekmez). require edilince global document / window kurulur.
class Node {
  constructor(tag) { this.tagName = String(tag).toUpperCase(); this.children = []; this.attrs = {}; this.style = {}; this.listeners = {}; this.parent = null;
    this._text = ''; this.className = ''; this.hidden = false; this.value = ''; this.checked = false; this.disabled = false; this.title = ''; this.type = ''; this.tabIndex = 0; this.placeholder=''; this.rowSpan=1; this.colSpan=1; this.scope=''; this.min='';this.max='';this.step='';this.rows=0;
    const self = this;
    this.classList = { add(c){ if(!self.has(c)) self.className = (self.className+' '+c).trim(); }, remove(c){ self.className = self.className.split(/\s+/).filter(x=>x!==c).join(' '); }, contains(c){ return self.has(c); }, toggle(c,on){ if(on===undefined) on=!self.has(c); on?this.add(c):this.remove(c); } };
  }
  has(c){ return this.className.split(/\s+/).indexOf(c)>=0; }
  appendChild(k){ if (k.parent) k.parent.children = k.parent.children.filter(x=>x!==k); k.parent=this; this.children.push(k); return k; }
  replaceChildren(...kids){ this.children.forEach(c=>c.parent=null); this.children=[]; this._text=''; kids.forEach(k=>this.appendChild(typeof k==='string'?new Text(k):k)); }
  setAttribute(k,v){ this.attrs[k]=String(v); } getAttribute(k){ return k in this.attrs ? this.attrs[k] : null; }
  addEventListener(t,f){ (this.listeners[t]=this.listeners[t]||[]).push(f); }
  fire(t,e){ e=Object.assign({ target:this, key:'', button:0, clientX:0, clientY:0, stopPropagation(){}, preventDefault(){} }, e||{}); let n=this; while(n){ (n.listeners[t]||[]).forEach(f=>f(e)); n=n.parent; } }
  get firstChild(){ return this.children[0]||null; }
  set textContent(v){ this.children=[]; this._text=String(v); }
  get textContent(){ return this._text + this.children.map(c=>c.textContent).join(''); }
  set innerHTML(v){ this._html=v; } get innerHTML(){ return this._html||''; }
  all(){ return this.children.reduce((a,c)=>a.concat([c], c.all? c.all():[]), []); }
  match(sel){ sel=sel.trim(); if(sel[0]==='.') return this.has(sel.slice(1)); return this.tagName===sel.toUpperCase(); }
  querySelectorAll(sel){ const parts=sel.split(','); return this.all().filter(n=>n.match && parts.some(p=>n.match(p))); }
  querySelector(sel){ return this.querySelectorAll(sel)[0]||null; }
  closest(sel){ let n=this; while(n){ if(n.match && n.match(sel)) return n; n=n.parent; } return null; }
  getBoundingClientRect(){ return { left:0, top:0, right:10, bottom:10, width:10, height:10 }; }
  focus(){}
}
class Text { constructor(t){ this.textContent=t; this.parent=null; } }
function extend(n) {
  n.dataset = {}; n.scrollTop = 0; n.scrollLeft = 0; n.offsetWidth = 100; n.offsetHeight = 100; n.clientWidth = 800; n.clientHeight = 600;
  n.setPointerCapture = () => {}; n.releasePointerCapture = () => {}; n.select = () => {}; n.blur = () => {}; n.contains = () => false;
  n.removeAttribute = () => {}; n.remove = () => {}; n.scrollIntoView = () => {}; n.options = []; n.selectedIndex = 0;
  n.hasAttribute = function (k) { return k in this.attrs; }; n.insertBefore = function (k) { return this.appendChild(k); };
  return n;
}
global.document = {
  createElement: t => extend(new Node(t)), createElementNS: (n, t) => extend(new Node(t)), createTextNode: t => new Text(t), elementFromPoint: () => null,
  addEventListener() {}, removeEventListener() {}, body: extend(new Node('body')), activeElement: null,
};
global.window = { addEventListener(){}, removeEventListener(){}, confirm:()=>true };
global.localStorage = { getItem() { return null; }, setItem() {} };
window.localStorage = global.localStorage;
window.requestAnimationFrame = f => setTimeout(f, 0);
global.requestAnimationFrame = window.requestAnimationFrame;
global.ResizeObserver = class { observe() {} disconnect() {} };
window.ResizeObserver = global.ResizeObserver;
window.getComputedStyle = () => ({});
global.getComputedStyle = window.getComputedStyle;
window.innerWidth = 1400; window.innerHeight = 900;
module.exports = { Node, Text };

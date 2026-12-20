<script setup>
/**
 * @file A static, original alpine landscape for the host status panel.
 * The deterministic paths render once, with no animation loop or network assets.
 */
const tones = ['#0a171e','#0b1e25','#122c32','#16383e','#20545a','#358385','#5ca8a1','#a2e5cd']
let seed = 18742
/** @brief Deterministic coordinates keep the horizon unchanged across refreshes. */
function random() {
  seed = (seed * 48271) % 2147483647
  return seed / 2147483647
}
const stars = Array.from({length: 78}, () =>
  [Math.floor(220 + random() * 840), Math.floor(random() * 222), random() * 1.1 + .28, random() * .6 + .18])
/** @brief Subdivide a ridge into small angled outcrops. */
function ridge(points, roughness, steps = 4) {
  const vertices = [points[0]]
  function segment(a, b, n) {
    if (n === 0) return vertices.push(b)
    const mid = [(a[0] + b[0]) >> 1, Math.round((a[1] + b[1]) / 2 + (random() - .5) * roughness * Math.pow(.57, steps - n))]
    segment(a, mid, n - 1)
    segment(mid, b, n - 1)
  }
  for (let i = 1; i < points.length; i++) segment(points[i-1], points[i], steps)
  return vertices.map(p => p.join(',')).join(' ')
}
const distant = ridge([[0,182],[214,216],[321,172],[387,201],[470,134],[511,175],[600,129],[668,185],[695,162],[755,202],[850,128],[879,147],[944,89],[991,156],[1080,108]],22)
const middle = ridge([[0,200],[300,241],[367,185],[414,205],[455,169],[513,222],[553,180],[607,213],[669,194],[736,222],[830,167],[851,185],[943,124],[1080,220]],15)
const left = ridge([[0,132],[250,183],[338,115],[416,201],[456,183],[500,224],[548,210],[640,247],[710,253]],14)
const right = ridge([[716,252],[829,198],[866,200],[981,107],[1080,82]],19)
const specks = Array.from({length: 70}, () => [430 + random()*670, 289 + random()*96, random()*6+1])
const peaks = [
  [470,134,'438 184 462 163 478 173 475 153 501 166'],
  [600,129,'584 175 603 151 619 169 614 150 639 168'],
  [944,89,'910 137 939 113 952 141 946 108 975 140'],
]
</script>
<template>
  <svg viewBox="0 0 1080 380" preserveAspectRatio="xMidYMid slice" class="scene" aria-hidden="true" focusable="false" v-once>
    <defs>
      <radialGradient id="sky" cx="66%" cy="58%" r="76%">
        <stop stop-color="#aef8ce"/><stop offset=".14" stop-color="#5cd7b5"/>
        <stop offset=".29" stop-color="#227e79"/><stop offset=".49" stop-color="#10404c"/>
        <stop offset=".76" stop-color="#102733"/><stop offset="1" stop-color="#0d1922"/>
      </radialGradient>
      <linearGradient id="dusk" x1="0" x2="0" y1="0" y2="1">
        <stop stop-color="#092430" stop-opacity=".18"/><stop offset="1" stop-color="#e0ffc2"/>
      </linearGradient>
      <linearGradient id="valley" x1=".5" y1="0" x2=".5" y2="1">
        <stop stop-color="#64b0a0"/><stop offset=".28" stop-color="#265458"/><stop offset=".65" stop-color="#102630"/><stop offset="1" stop-color="#0a181f"/>
      </linearGradient>
      <linearGradient id="planet" x1=".3" y1="0" x2=".6" y2=".9">
        <stop stop-color="#fff6bc"/><stop offset=".5" stop-color="#d4ffd0" stop-opacity=".78"/><stop offset="1" stop-color="#b8f7cb" stop-opacity=".08"/>
      </linearGradient>
      <linearGradient id="sweep" x1="0" x2="1" y1="0" y2="0">
        <stop stop-color="#16d79c" stop-opacity=".1"/><stop offset=".54" stop-color="#53ffd0"/><stop offset="1" stop-color="#e3ffe3"/>
      </linearGradient>
      <linearGradient id="fall" x1="0" x2="1" y1="0" y2="0">
        <stop stop-color="#0f191f"/><stop offset=".16" stop-color="#0f191f" stop-opacity=".98"/>
        <stop offset=".41" stop-color="#0f191f" stop-opacity=".68"/><stop offset=".61" stop-color="#0f191f" stop-opacity="0"/>
      </linearGradient>
      <filter id="aura" x="-60%" y="-60%" width="220%" height="220%"><feGaussianBlur stdDeviation="8"/></filter>
      <path id="river" d="M304 416 C448 321 870 361 866 324 C865 297 597 306 617 277 Q623 267 718 249"/>
    </defs>
    <path fill="url(#sky)" d="M0 0H1080V380H0Z"/>
    <g fill="#d4fff2"><circle v-for="([x,y,r,o],i) in stars" :key="i" :cx="x" :cy="y" :r="r" :opacity="o"/></g>
    <circle cx="709" cy="166" r="115" fill="none" stroke="#bdfcec" stroke-opacity=".25" stroke-dasharray="1 8"/>
    <circle cx="709" cy="166" r="97" fill="none" stroke="#c9ffe5" stroke-opacity=".43"/>
    <circle cx="709" cy="166" r="83" fill="url(#planet)" />
    <path d="M349 138 787 157 475 156ZM702 182 1104 121 958 153Z" fill="#cef9d5" opacity=".17"/>
    <path d="M484 113 572 83M890 52l65-24" stroke="#d6ffe7" opacity=".6"/>
    <circle cx="890" cy="52" r="1.7" fill="#e2ffdf"/>
    <polygon :points="distant+' 1080,310 0,310'" fill="#267879"/>
    <polygon :points="distant+' 1080,310 0,310'" fill="url(#dusk)" opacity=".7"/>
    <polygon v-for="[x,y,edge] in peaks" :key="x" :points="x+','+y+' '+edge" fill="#b1eed0" opacity=".56"/>
    <polygon :points="middle+' 1080,282 0,282'" fill="#26646a"/>
    <path d="M364 231 455 169l-21 44 35-12-3 27 85-45-50 61zM685 233l147-68-38 46 27-10-9 21 121-89-66 96" fill="#71aa9d" opacity=".5"/>
    <path d="M0 268 552 241 691 245 853 230 1080 228V380H0Z" fill="url(#valley)"/>
    <polygon :points="left+' 586,263 513,292 0,308'" fill="#13313d"/>
    <polygon :points="right+' 1080,339 996,289 785,262'" fill="#12343d"/>
    <path d="m832 201 35-3 112-90-61 85 19-9-43 30-124 33zM548 211l58 27-36-5 27 18-52-28-29 15Z" fill="#24535b"/>
    <path d="m728 250 352-99v151l-85-18-92-23z" fill="#0f2732"/>
    <g opacity=".5">
      <path v-for="([x,y,l],i) in specks" :key="i" :d="'M'+x+' '+y+'h'+l" :stroke="tones[i%5]" stroke-width="1.2"/>
    </g>
    <path d="M0 259 152 188 242 216 325 160 399 223 417 211 525 259 600 271 478 321 397 377 0 380ZM1080 170 960 230 930 221 808 265 924 295 923 307 1080 355Z" fill="#0b202b"/>
    <path d="M1080 207 1013 249 989 253 974 265 923 277 951 288 1080 314ZM0 310 421 218 400 246 435 241 564 274 451 321 469 330 280 380H0Z" fill="#091820"/>
    <path d="M1080 322 973 300 915 316 926 334 860 352 796 380H1080ZM687 380l144-36 40-20-103 15-169 10-85 31" fill="#0b181f"/>
    <use href="#river" stroke="#1bfab8" stroke-width="16" fill="none" filter="url(#aura)" opacity=".55"/>
    <path d="M298 424C436 316 865 358 863 324C862 300 593 305 615 277Q622 267 718 249Q629 268 620 278C601 301 870 291 873 324C877 369 502 341 375 419Z" fill="url(#sweep)"/>
    <use href="#river" stroke="#afffe5" stroke-width="2" fill="none"/>
    <path d="M277 390C441 320 837 343 845 323S610 303 606 278M454 394C647 349 889 368 889 322Q888 303 771 297" stroke="#4ffed6" fill="none" stroke-width="1.4"/>
    <!-- A small lookout perched on the ridge, facing the light. -->
    <path d="M1080 225 1004 248 960 244 934 252 892 242 860 248 823 243 790 251 808 258 817 269 861 277 884 292 914 297 931 309 979 308 1080 337Z" fill="#071822"/>
    <path d="M790 251 815 244 850 246 870 241 894 241 930 251 970 247 906 257 861 254 843 260 804 256Z" fill="#206064"/>
    <path d="M793 251 843 245 873 249 856 248 819 255Z" fill="#95ecd0"/>
    <path d="M796 253 831 249 852 253 887 246 942 252 1080 212 1080 342 959 310 925 298 862 277 864 269 820 265Z" fill="#091821"/>
    <g class="watcher">
      <path d="M906 235c36-1 60 6 53 26-6 17-32 16-29 36" stroke="#16444a" stroke-width="15" stroke-linecap="round" fill="none"/>
      <path d="M902 236c42 0 61 8 57 25-5 20-31 18-28 36" stroke="#07131d" stroke-width="14" stroke-linecap="round" fill="none"/>
      <path d="M844 247q-.5-4 8-7l2-32-4 3q5-17 3-27l-2 3q-2-8 .3-14l-5 1 2-4-13-2-4-4q-3-1-6-8l-1-3 9-5q2-9 10-13l-1-19q7 3 15 14 6-1 15 2 11-14 17-14l-4 23q9 11 5 25l4 4-6-1c-1 14 21 20 29 42 4 12 3 28-4 33q-8 6-32 4l-19 1-4-2q-12 3-15 0Z" fill="#08151f"/>
      <path d="M862 181q11 18 8 40l-1 14 7 3-13 1-1-23 1-14-6 9Z" fill="#102631"/>
      <path d="M922 237q-20-61-43-27 8-21 21-14l-11-17q37 27 33 58Z" fill="#0c202c"/>
      <path d="M844 247q-.5-4 8-7l2-32-4 3q5-17 3-27l-2 3q-2-8 .3-14l-5 1 2-4-13-2-4-4q-3-1-6-8l-1-3 9-5q2-9 10-13l-1-19q7 3 15 14 6-1 15 2 11-14 17-14" stroke="#91f4d4" fill="none" stroke-width="1.8" stroke-linejoin="round"/>
      <path d="m844 120 3 15 8-4zm32 15 11-12-5 15zm-44 15 12-7-5 8Z" fill="#226963"/>
      <path d="M842 146q-2 5-6 4l1-3Z" fill="#f5ffd5"/>
      <path d="m838 158-22-1m23 3-17 5" stroke="#b0ffde" opacity=".75" fill="none"/>
      <path d="M851 179q20 3 39-8l2 4q-13 10-40 9Z" fill="#27766f"/>
      <path d="M851 179q20 3 39-8" stroke="#9afdda" stroke-width="2" fill="none"/>
      <path d="M852 181q-12 0-16 7c-9 11-20-3-31 11 7-2 12-2 19 0 15 4 19-14 28-15Z" fill="#7ae8bf"/>
      <circle cx="853" cy="186" r="3.5" fill="#dfffba"/>
    </g>
    <g fill="#e1ffdf">
      <path d="M785 107q1 7 7 8-6 1-7 8-1-7-7-8 6-1 7-8zM963 65q1 5 5 6-4 1-5 6-1-5-5-6 4-1 5-6zM635 69q1 5 5 6-4 1-5 6-1-5-5-6 4-1 5-6z"/>
      <circle cx="799" cy="136" r="1.4"/><circle cx="1000" cy="162" r="1.1"/><circle cx="654" cy="95" r="1.1"/>
    </g>
    <path fill="url(#fall)" d="M0 0H1080V380H0Z"/>
  </svg>
</template>

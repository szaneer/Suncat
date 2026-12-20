/**
 * @file upscale.js
 * @brief Compare exactly the trained 12-unit shader to bilinear and Catmull-Rom on an original test scene.
 * Uses four sub-pixels per invocation. No extra video frames, inference service or file loading.
 */
const imageWidth=1280,imageHeight=720
const lowWidth=imageWidth/2,lowHeight=imageHeight/2
const Y=(a,i)=>.2126*a[i]+.7152*a[i+1]+.0722*a[i+2]

/** @brief Reference inference and three spatial baselines using a common 8-bit luma source. */
function makeImages() {
  const source=rayPixels(imageWidth,imageHeight,0)
  const original=source.data
  const luma=new Float32Array(lowWidth*lowHeight)
  const color=new Float32Array(luma.length*3)
  const refs=[new ImageData(imageWidth,imageHeight),new ImageData(imageWidth,imageHeight),new ImageData(imageWidth,imageHeight)]
  const mse=[0,0,0]
  for(let i=0;i<luma.length;i++) {
    const x=i%lowWidth,y=Math.floor(i/lowWidth)
    const index=(2*y*imageWidth+2*x)*4
    for(let k=0;k<3;k++) {
      const j=index+k, r=j+4*imageWidth
      color[i*3+k]=(original[j]+original[j+4]+original[r]+original[r+4])*.25
    }
    luma[i]=Math.round(Y(color,i*3))
  }

  const at=(x,y)=>clamp(y,0,lowHeight-1)*lowWidth+clamp(x,0,lowWidth-1)
  const kernels=[[-3,29,111,-9],[-9,111,29,-3]]
  const cubic=new Float32Array(imageWidth*lowHeight)
  for(let y=0;y<lowHeight;y++) {
    for(let x=0;x<imageWidth;x++) {
      const left=(x>>1)-2+(x&1), kernel=kernels[x&1]
      for(let k=0;k<4;k++) cubic[y*imageWidth+x]+=luma[at(left+k,y)]*kernel[k]/128
    }
  }
  const hidden=new Float32Array(12)
  for(let y=0;y<lowHeight;y++) {
    for(let x=0;x<lowWidth;x++) {
      const center=luma[at(x,y)]
      let lo=0,hi=0,n=0
      hidden.fill(0)
      for(let dy=-1;dy<=1;dy++) for(let dx=-1;dx<=1;dx++) {
        if(!(dy||dx)) continue
        const z=luma[at(x+dx,y+dy)]-center
        lo=Math.min(lo,z); hi=Math.max(hi,z)
        for(let a=0;a<12;a++) hidden[a]+=z*weights.input[n][a]
        n++
      }
      for(let k=0;k<4;k++) {
        const row=k>>1,col=k&1,ox=x+(col?1:-1),oy=y+(row?1:-1)
        const i0=at(x,y),i1=at(ox,y),i2=at(x,oy),i3=at(ox,oy)
        const base=(9*center+3*luma[i1]+3*luma[i2]+luma[i3])/16
        let detail=base-center
        for(let a=0;a<12;a++) detail+=Math.max(0,hidden[a])*weights.output[a][k]
        const learned=center+clamp(detail,lo,hi)
        const px=x*2+col,py=y*2+row,idx=(py*imageWidth+px)*4
        let cubicY=0
        for(let a=0;a<4;a++) cubicY+=cubic[clamp(y-2+row+a,0,lowHeight-1)*imageWidth+px]*kernels[row][a]/128
        const ref=Y(original,idx)
        mse[0]+=(ref-base)**2; mse[1]+=(ref-clamp(cubicY,0,255))**2; mse[2]+=(ref-learned)**2
        // Preserve a common bilinear chroma reconstruction for each candidate.
        for(let ch=0;ch<3;ch++) {
          const rgb=(9*color[i0*3+ch]+3*color[i1*3+ch]+3*color[i2*3+ch]+color[i3*3+ch])/16
          refs[0].data[idx+ch]=rgb
          refs[1].data[idx+ch]=rgb+cubicY-base
          refs[2].data[idx+ch]=rgb+learned-base
        }
        for(const view of refs) view.data[idx+3]=255
      }
    }
  }
  const result={}
  for(const [i, frame] of [...refs,source].entries()) {
    const temp=document.createElement('canvas')
    temp.width=imageWidth; temp.height=imageHeight
    temp.getContext('2d').putImageData(frame,0,0)
    result[['linear','cubic','neural','source'][i]]={canvas:temp,
      score:i===3?null:10*Math.log10(255**2*imageWidth*imageHeight/mse[i])}
  }
  return result
}

let images
/** @brief Apply a movable, keyboard-accessible cut between the two reconstructions. */
function compare() {
  if(!images) images=makeImages()
  const canvas=$('image'), width=canvas.width, height=canvas.height
  const c=canvas.getContext('2d')
  const zoom=Number(document.querySelector('input[name=zoom]:checked').value)
  const w=width/zoom,h=height/zoom
  const index=$('method').value, baseline=images[index]
  const compareName=$('method').selectedOptions[0].text
  $('methodName').textContent=$('leftChip').textContent=compareName
  $('baseScore').textContent=baseline.score===null?'Reference':baseline.score.toFixed(2)+' dB'
  $('neuralScore').textContent=images.neural.score.toFixed(2)+' dB'
  $('neuralScore').classList.toggle('worse',baseline.score!==null&&images.neural.score<baseline.score)
  const u=Number($('reveal').value)/100
  const split=width*(u+(0.5-u)*36/Math.max(1,canvas.clientWidth))
  const left=(width-w)*.72, top=(height-h)*.49
  c.imageSmoothingEnabled=zoom===1
  c.drawImage(baseline.canvas,left,top,w,h,0,0,width,height)
  c.save()
  c.beginPath();c.rect(split,0,width-split,height);c.clip()
  c.drawImage(images.neural.canvas,left,top,w,h,0,0,width,height)
  c.restore()
  c.fillStyle='#ffffffed'
  c.fillRect(split-1,0,2,height)
}

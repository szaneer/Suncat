/** @file Render identical pinhole camera rays in WebGL2 and a lower-resolution CPU fallback. */
const world = panorama()
let worldPixels
const sceneW = world.width, sceneH = world.height
const stageAspect = 864/504

/** @brief Return the optional camera preview shift (degrees) at the 70%-width midline. */
function rayShift(amount) {
  const old = Math.atan(.4)
  return (Math.atan(.4 + clamp(Math.tan(old + amount * rad) - .4, -.05, .05)) - old) / rad
}

/** @brief Cubic smoothstep used to match the Vulkan guard zones. */
function fade(a,b,t) {
  const k = clamp((t-a)/(b-a), 0, 1)
  return k*k*(3-2*k)
}

/** @brief Sample cylindrical scenery with the perspective projection of a virtual 90 degree camera. */
function rayPixels(w,h,degrees,correction=0) {
  if (!worldPixels) worldPixels = world.getContext('2d').getImageData(0,0,sceneW,sceneH).data
  const target = new ImageData(w,h)
  const data = target.data
  const yaw = degrees*rad, turn = correction*rad, cs=Math.cos(turn), sn=Math.sin(turn)
  const a=w/h, scale=sceneW/TAU
  for (let x=0;x<w;x++) {
    const u=(2*x+1)/w-1
    const z=Math.max(.2,cs-sn*u)
    const offset=clamp((u*cs + sn)/z-u,-.05,.05)
    const angle=yaw+Math.atan(u), yfactor=scale/a/Math.hypot(1,u)
    for (let y=0;y<h;y++) {
      let v=(2*y+1)/h-1, col=angle, row=v*yfactor
      if(correction) {
        const mask=(1-fade(.62,.94,Math.max(Math.abs(u),Math.abs(v))))*fade(.055,.38,Math.hypot(u*a,v))
        const s = u+offset*mask
        v += clamp(v/z-v,-.05,.05)*mask
        col = yaw+Math.atan(s)
        row = scale/a*v/Math.hypot(1,s)
      }
      const su = Math.floor(sceneW*.5 + col*scale)&(sceneW-1)
      const sv = clamp(Math.floor(sceneH*.5+row),0,sceneH-1)
      const index=(sv*sceneW+su)*4, out=(y*w+x)*4
      data[out]=worldPixels[index]
      data[out+1]=worldPixels[index+1]
      data[out+2]=worldPixels[index+2]
      data[out+3]=255
    }
  }
  return target
}

/** @brief Compile the production turn hook, adapting only the texture sampling macros. */
function renderer(canvas) {
  const gl = canvas.getContext('webgl2', {alpha:false, antialias:false, preserveDrawingBuffer:true, depth:false})
  if (!gl) {
    canvas.width=432
    canvas.height=252
    const ctx=canvas.getContext('2d')
    return (degrees,turn)=>ctx.putImageData(rayPixels(canvas.width,canvas.height,degrees,turn),0,0)
  }
  const compile = (type, code) => {
    const s=gl.createShader(type)
    gl.shaderSource(s, code)
    gl.compileShader(s)
    if (!gl.getShaderParameter(s,gl.COMPILE_STATUS)) throw new Error(gl.getShaderInfoLog(s))
    return s
  }
  const program=gl.createProgram()
  gl.attachShader(program,compile(gl.VERTEX_SHADER, '#version 300 es\nvoid main(){vec2 p=vec2(float((gl_VertexID<<1)&2),float(gl_VertexID&2));gl_Position=vec4(p*2.0-1.0,0,1);}'))
  gl.attachShader(program,compile(gl.FRAGMENT_SHADER, fragmentShader))
  gl.linkProgram(program)
  if (!gl.getProgramParameter(program,gl.LINK_STATUS)) throw new Error(gl.getProgramInfoLog(program))
  gl.useProgram(program)
  const landscape=gl.createTexture()
  gl.bindTexture(gl.TEXTURE_2D, landscape)
  gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MIN_FILTER,gl.LINEAR)
  gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MAG_FILTER,gl.LINEAR)
  gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_WRAP_S,gl.REPEAT)
  gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_WRAP_T,gl.CLAMP_TO_EDGE)
  gl.texImage2D(gl.TEXTURE_2D,0,gl.RGBA,gl.RGBA,gl.UNSIGNED_BYTE,world)
  gl.viewport(0,0,canvas.width,canvas.height)
  const angle=gl.getUniformLocation(program,'heading')
  const yaw=gl.getUniformLocation(program,'sc_yaw')
  return (degrees,turn)=>{
    gl.uniform1f(angle,degrees*rad)
    gl.uniform1f(yaw,turn*rad)
    gl.drawArrays(gl.TRIANGLES,0,3)
  }
}

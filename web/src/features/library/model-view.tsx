import { useEffect, useRef, useState } from 'react'
import { LoaderCircle, Pause, Play, RotateCcw } from 'lucide-react'
import { Button } from '@/components/ui/button'
import {
  AnimationMixer,
  Box3,
  Color,
  DirectionalLight,
  HemisphereLight,
  LoadingManager,
  Material,
  Mesh,
  PerspectiveCamera,
  Scene,
  Texture,
  Vector3,
  WebGLRenderer,
  Group,
  type Object3D,
} from 'three'
import { prepareExport } from './materials'
import { GLTFLoader } from 'three/examples/jsm/loaders/GLTFLoader.js'
import { FBXLoader } from 'three/examples/jsm/loaders/FBXLoader.js'
import { OrbitControls } from 'three/examples/jsm/controls/OrbitControls.js'
import { MeshoptDecoder } from 'three/examples/jsm/libs/meshopt_decoder.module.js'
import { url, type Asset, type Index } from './data'

function release(object: Object3D) {
  const seen = new Set<Material>()
  object.traverse((node) => {
    if (!(node instanceof Mesh)) return
    node.geometry?.dispose()
    if ('skeleton' in node) (node.skeleton as { dispose?: () => void })?.dispose?.()
    for (const m of Array.isArray(node.material) ? node.material : [node.material]) {
      if (!m || seen.has(m)) continue
      seen.add(m)
      for (const texture of Object.values(m))
        if (texture instanceof Texture) {
          texture.dispose()
          if (typeof ImageBitmap !== 'undefined' && texture.image instanceof ImageBitmap)
            texture.image.close()
        }
      m.dispose()
    }
  })
  object.clear()
}

type Controls = { reset: () => void; play: () => boolean }
type Props = { asset: Asset; index: Index; fail: () => void }
export default function ModelView({ asset: a, index, fail }: Props) {
  const wrap = useRef<HTMLDivElement>(null)
  const buttons = useRef<Controls | undefined>(undefined)
  const [ready, setReady] = useState(false)
  const [motion, setMotion] = useState(false)
  const [playing, setPlaying] = useState(false)
  const [partial, setPartial] = useState(false)
  const references = useRef(index.byId)
  useEffect(() => {
    const el = wrap.current!
    const cancel = new AbortController()
    const signal = cancel.signal
    let close = () => {}
    let render = () => {}
    const resources = new Set<Group>()
    const manager = new LoadingManager()
    const textures = new Map<string, string>()
    const getFile = (s: string) => s.split(/[\\/]/).at(-1)?.toLowerCase() || ''
    const base = a.rig ? references.current.get(a.rig) : a
    for (const t of [...a.textures, ...(base?.textures ?? [])]) {
      const tex = references.current.get(t)
      if (tex?.preview === 'image') textures.set(getFile(tex.path), url(t))
    }
    manager.setURLModifier((path) => {
      if (
        path.startsWith('blob:') ||
        /^data:image\/(png|jpeg|webp|gif|bmp);base64,/i.test(path)
      )
        return path
      const saved = textures.get(getFile(path))
      if (saved) return saved
      if (!signal.aborted) setPartial(true)
      return 'data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jRZkAAAAASUVORK5CYII='
    })
    manager.onLoad = () => render()
    manager.onError = () => {
      if (!signal.aborted) setPartial(true)
    }
    async function load(item: Asset) {
      const result = await fetch(url(item.id), { signal })
      if (!result.ok) throw new Error('无法读取模型')
      const data = await result.arrayBuffer()
      signal.throwIfAborted()
      let root: Group
      if (item.format === 'GLB') {
        const gltf = await new GLTFLoader(manager)
          .setMeshoptDecoder(MeshoptDecoder)
          .parseAsync(data, '')
        root = gltf.scene
        root.animations = gltf.animations
      } else root = new FBXLoader(manager).parse(data, '')
      if (signal.aborted) {
        release(root)
        signal.throwIfAborted()
      }
      resources.add(root)
      return root
    }
    async function open() {
      if (!base) throw new Error('缺少关联模型')
      const raw = await load(base)
      const clip = (a.rig ? await load(a) : raw).animations[0]
      signal.throwIfAborted()
      raw.updateMatrixWorld(true)
      const bounds = new Box3().setFromObject(raw, true)
      const object = new Group()
      object.add(raw)
      if (base.hints) {
        prepareExport(raw, base.hints, manager, [...textures.keys()])
        object.rotation.set(
          base.hints.zUp ? -Math.PI / 2 : 0,
          base.hints.frontX ? -Math.PI / 2 : 0,
          0,
          'YXZ'
        )
      }
      object.updateMatrix()
      bounds.applyMatrix4(object.matrix)
      if (bounds.isEmpty()) throw new Error('模型中没有可显示的网格')
      const center = bounds.getCenter(new Vector3())
      const size = bounds.getSize(new Vector3())
      const side = !base.hints && size.z > size.x * 1.4
      const span = Math.max(size.x, size.y, size.z)
      if (!Number.isFinite(span) || span <= 0) throw new Error('模型范围无效')
      const scene = new Scene()
      scene.background = new Color(0xeceff3)
      const camera = new PerspectiveCamera(36, 1, span * 0.005, span * 100)
      const renderer = new WebGLRenderer({
        antialias: true,
        alpha: false,
        powerPreference: 'low-power',
      })
      renderer.setPixelRatio(Math.min(1.65, window.devicePixelRatio))
      const canvas = renderer.domElement
      canvas.setAttribute('aria-label', '三维模型')
      canvas.className = 'block h-full w-full'
      el.append(canvas)
      const orbit = new OrbitControls(camera, canvas)
      const key = new DirectionalLight(0xfffaf6, 1.35)
      key.position.set(2, 4, 3)
      const back = new DirectionalLight(0xf2f6ff, 1.0)
      back.position.set(-4, 1, -3)
      scene.add(object, new HemisphereLight(0xffffff, 0xe2e5ed, 2.05), key, back)
      const mixer = clip ? new AnimationMixer(raw) : null
      if (mixer && clip) {
        mixer.clipAction(clip).play()
        mixer.update(0)
        setMotion(true)
      }
      let rolling = false
      let frame = 0
      let prev = 0
      render = () => {
        if (!signal.aborted) renderer.render(scene, camera)
      }
      const tick = (now: number) => {
        if (!rolling || signal.aborted) return
        if (now - prev > 30) {
          mixer?.update(Math.min(0.1, (now - prev) / 1000))
          prev = now
          render()
        }
        frame = requestAnimationFrame(tick)
      }
      const play = () => {
        rolling = !rolling
        if (rolling) {
          prev = performance.now()
          frame = requestAnimationFrame(tick)
        } else cancelAnimationFrame(frame)
        return rolling
      }
      const reset = () => {
        const distance =
          (1.14 * Math.max(size.y, (side ? size.z : size.x) / camera.aspect)) /
            (2 * Math.tan((camera.fov * Math.PI) / 360)) +
          (side ? size.x : size.z) * 0.25
        orbit.target.copy(center)
        camera.position
          .copy(center)
          .add(side ? new Vector3(distance, 0, 0) : new Vector3(0, 0, distance))
        orbit.minDistance = span * 0.12
        orbit.maxDistance = span * 16
        orbit.update()
        render()
      }
      let first = true
      const resize = () => {
        const w = el.clientWidth,
          h = el.clientHeight
        if (w < 1 || h < 1) return
        renderer.setSize(w, h, false)
        camera.aspect = w / h
        camera.updateProjectionMatrix()
        if (first) {
          first = false
          reset()
        } else render()
      }
      const observer = new ResizeObserver(resize)
      close = () => {
        cancelAnimationFrame(frame)
        observer.disconnect()
        orbit.dispose()
        if (mixer) {
          mixer.stopAllAction()
          mixer.uncacheRoot(raw)
        }
        renderer.dispose()
        renderer.forceContextLoss()
        canvas.remove()
        buttons.current = undefined
      }
      buttons.current = { reset, play }
      orbit.addEventListener('change', render)
      observer.observe(el)
      resize()
      setReady(true)
    }
    open().catch(() => {
      if (!signal.aborted) fail()
    })
    return () => {
      cancel.abort()
      close()
      for (const object of resources) release(object)
      resources.clear()
    }
  }, [a.id, fail])
  return (
    <>
      <div
        ref={wrap}
        data-model={ready ? 'ready' : 'loading'}
        className='absolute inset-x-0 top-0 bottom-11'
      />
      <div className='absolute inset-x-0 bottom-0 h-11 bg-[#eceff3]' />
      {!ready ? (
        <div
          role='status'
          className='absolute flex items-center gap-2 rounded-md bg-background/90 px-3 py-2 text-sm'
        >
          <LoaderCircle className='size-4 animate-spin' />
          正在读取三维文件
        </div>
      ) : (
        <>
          {partial && (
            <span className='absolute start-3 top-3 rounded bg-background/90 px-2 py-1 text-sm'>
              部分贴图不可用
            </span>
          )}
          <div className='absolute bottom-3 flex items-center gap-2 rounded-lg border bg-background/95 p-1 shadow-sm'>
            <span className='px-2 text-sm text-muted-foreground max-lg:hidden'>
              拖动旋转 · 滚轮缩放
            </span>
            {motion && (
              <Button
                size='sm'
                variant='outline'
                onClick={() => setPlaying(buttons.current?.play() ?? false)}
              >
                {playing ? <Pause /> : <Play />}
                {playing ? '暂停动作' : '播放动作'}
              </Button>
            )}
            <Button size='sm' variant='ghost' onClick={() => buttons.current?.reset()}>
              <RotateCcw />
              复位
            </Button>
          </div>
        </>
      )}
    </>
  )
}

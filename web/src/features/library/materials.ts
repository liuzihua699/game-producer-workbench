import {
  Mesh,
  MeshPhongMaterial,
  SRGBColorSpace,
  TextureLoader,
  type Group,
  type BufferGeometry,
  type LoadingManager,
} from 'three'
import type { Asset } from './data'

// The binary exporter interleaves hundreds of runs of two materials. For opaque meshes,
// group the same triangles by material once to avoid hundreds of draw calls on each drag.
function batch(geo: BufferGeometry, count: number) {
  if (
    geo.index ||
    geo.groups.length < 40 ||
    geo.groups.some((g) => (g.materialIndex ?? 0) >= count)
  )
    return
  const groups = geo.groups
    .slice()
    .sort((a, b) => (a.materialIndex ?? 0) - (b.materialIndex ?? 0))
  const indices: number[] = []
  geo.clearGroups()
  let prev = -1
  for (const g of groups) {
    if (prev !== (g.materialIndex ?? 0)) {
      prev = g.materialIndex ?? 0
      geo.addGroup(indices.length, 0, prev)
    }
    geo.groups[geo.groups.length - 1].count += g.count
    for (let i = 0; i < g.count; i++) indices.push(g.start + i)
  }
  geo.setIndex(indices)
}

// Export manifests explicitly distinguish shader masks from vertex albedo.
// The 4x4 expression sheet uses the first neutral face for the local 3D preview.
export function prepareExport(
  object: Group,
  hints: NonNullable<Asset['hints']>,
  manager: LoadingManager,
  textures: string[]
) {
  if (!hints.mask) return
  object.traverse((node) => {
    if (!(node instanceof Mesh)) return
    const geo = node.geometry
    const list = Array.isArray(node.material) ? node.material : [node.material]
    const base = list.find((m) => m.map && m.name.endsWith('_Body'))?.map
    const face = textures.find((p) => p.includes('_faceatlas.'))
    if (list.every((m) => !m.transparent)) batch(geo, list.length)
    for (const mat of list) {
      mat.vertexColors = false
      if (!(mat instanceof MeshPhongMaterial)) continue
      mat.specular.setHex(0x111111)
      mat.shininess = 9
      if (!base || !hints.faceAtlas || !mat.name.endsWith('_Face') || !geo.attributes.uv1)
        continue
      mat.color.setHex(0xffffff)
      if (!face || !geo.attributes.color) {
        mat.map = base.clone()
        mat.map!.channel = 1
        continue
      }
      const atlas = new TextureLoader(manager).load(face)
      atlas.colorSpace = SRGBColorSpace
      mat.addEventListener('dispose', () => atlas.dispose())
      mat.map = base
      geo.setAttribute('bodyUv', geo.attributes.uv1)
      geo.setAttribute('maskRgb', geo.attributes.color)
      mat.customProgramCacheKey = () => 'neutralFace'
      mat.onBeforeCompile = (shader) => {
        shader.uniforms.faceAtlas = { value: atlas }
        const vary = 'varying vec2 sourceUv;\nvarying float coverage;\n'
        // FBXLoader has converted the color triplet from sRGB. Convert its red
        // coverage channel back to the linear mask stored in the export.
        shader.vertexShader =
          vary +
          'attribute vec2 bodyUv;\nattribute vec3 maskRgb;\n' +
          shader.vertexShader.replace(
            '#include <uv_vertex>',
            '#include <uv_vertex>\nsourceUv = bodyUv;\ncoverage = maskRgb.r < .0031308 ? 12.92 * maskRgb.r : 1.055 * pow(maskRgb.r, .4166667) - .055;'
          )
        shader.fragmentShader =
          vary +
          'uniform sampler2D faceAtlas;\n' +
          shader.fragmentShader.replace(
            '#include <map_fragment>',
            'diffuseColor *= mix(texture2D(map, sourceUv), texture2D(faceAtlas, vMapUv * .25 + vec2(0., .75)), clamp(coverage,0.,1.));'
          )
      }
    }
  })
}

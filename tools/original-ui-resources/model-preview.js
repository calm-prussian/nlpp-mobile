import * as THREE from "three";
import { ColladaLoader } from "./vendor/three/addons/loaders/ColladaLoader.js";
import { OrbitControls } from "./vendor/three/addons/controls/OrbitControls.js";

function disposeModel(model) {
  const resources = new Set();
  model.traverse(object => {
    if (object.geometry) resources.add(object.geometry);
    if (object.skeleton) resources.add(object.skeleton);
    const materials = Array.isArray(object.material) ? object.material : [object.material];
    for (const material of materials.filter(Boolean)) {
      resources.add(material);
      for (const value of Object.values(material)) if (value?.isTexture) resources.add(value);
    }
  });
  for (const resource of resources) resource.dispose();
}

async function loadModel(source, assetRoot, signal) {
  const url = new URL(source, location.href);
  const root = new URL(assetRoot, location.href);
  const response = await fetch(url, { signal });
  if (!response.ok) throw new Error("模型文件读取失败");
  const xml = await response.text();
  if (signal.aborted) return null;

  let loading = false;
  let finishTextures;
  const texturesReady = new Promise(resolve => { finishTextures = resolve; });
  const manager = new THREE.LoadingManager(finishTextures);
  manager.onStart = () => { loading = true; };
  manager.setURLModifier(value => {
    const asset = new URL(value, url);
    if (asset.origin !== root.origin || !asset.pathname.startsWith(root.pathname)) {
      throw new Error("模型引用了 ROMFS 目录外的贴图");
    }
    return asset.href;
  });

  const model = new ColladaLoader(manager).parse(xml, new URL(".", url).href).scene;
  if (!model) throw new Error("DAE 缺少模型场景");
  if (loading) {
    signal.addEventListener("abort", finishTextures, { once: true });
    try {
      await texturesReady;
    } finally {
      signal.removeEventListener("abort", finishTextures);
    }
  }
  if (signal.aborted) {
    disposeModel(model);
    return null;
  }
  return model;
}

function frameModel(model, aspect) {
  const bounds = new THREE.Box3().setFromObject(model, true);
  const center = bounds.getCenter(new THREE.Vector3());
  const radius = bounds.getSize(new THREE.Vector3()).length() / 2;
  if (!Number.isFinite(radius) || radius <= 0) throw new Error("模型没有可绘制的网格");
  const scene = new THREE.Scene();
  scene.add(model, new THREE.HemisphereLight(0xffffff, 0x8292a8, 2));
  const light = new THREE.DirectionalLight(0xffffff, 2);
  light.position.set(4, 8, 10);
  scene.add(light);

  const camera = new THREE.PerspectiveCamera(42, aspect, radius / 1000, radius * 100);
  const halfAngle = Math.atan(Math.tan(THREE.MathUtils.degToRad(21)) * Math.min(1, aspect));
  const distance = radius / Math.sin(halfAngle);
  camera.position.copy(center).add(new THREE.Vector3(0.9, 0.55, 2.4).normalize().multiplyScalar(distance));
  camera.lookAt(center);
  return { scene, camera, center, radius };
}

let thumbnailRenderer;

export async function renderThumbnail(source, assetRoot, signal) {
  const model = await loadModel(source, assetRoot, signal);
  if (!model) return null;
  try {
    if (signal.aborted) return null;
    const width = 280;
    const height = 160;
    const { scene, camera } = frameModel(model, width / height);
    if (!thumbnailRenderer) {
      thumbnailRenderer = new THREE.WebGLRenderer({ antialias: true, alpha: true });
      thumbnailRenderer.setSize(width, height);
    }
    thumbnailRenderer.render(scene, camera);
    return thumbnailRenderer.domElement.toDataURL("image/png");
  } finally {
    disposeModel(model);
    // Clear the renderer's references to the most recent scene.
    thumbnailRenderer?.renderLists.dispose();
  }
}

export async function previewModel(container, source, assetRoot, signal) {
  const model = await loadModel(source, assetRoot, signal);
  if (!model) return;
  let renderer;
  let controls;
  let resize;
  const dispose = () => {
    resize?.disconnect();
    controls?.dispose();
    disposeModel(model);
    renderer?.dispose();
    renderer?.forceContextLoss();
    renderer?.domElement.remove();
  };
  if (signal.aborted) {
    dispose();
    return;
  }
  signal.addEventListener("abort", dispose, { once: true });

  try {
    renderer = new THREE.WebGLRenderer({ antialias: true, alpha: true });
    renderer.setPixelRatio(Math.min(devicePixelRatio, 2));
    const { scene, camera, center, radius } = frameModel(model, container.clientWidth / container.clientHeight);
    const render = () => renderer.render(scene, camera);
    controls = new OrbitControls(camera, renderer.domElement);
    controls.target.copy(center);
    controls.maxDistance = radius * 25;
    controls.addEventListener("change", render);
    controls.update();
    container.replaceChildren(renderer.domElement);
    resize = new ResizeObserver(() => {
      const width = container.clientWidth;
      const height = container.clientHeight;
      if (!width || !height || signal.aborted) return;
      renderer.setSize(width, height, false);
      camera.aspect = width / height;
      camera.updateProjectionMatrix();
      render();
    });
    resize.observe(container);
  } catch (error) {
    signal.removeEventListener("abort", dispose);
    dispose();
    throw error;
  }
}

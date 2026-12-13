// The XR demo's sample document, shared by the full-page demo (xr.html) and Components ▸ Plugins ▸ XR. Two scenes: a
// courtyard with a model, shapes, text, a picture and an HTML panel, and a 360° panorama linked to it by hotspots.

const file = (url) => url.href;
export const ASSETS = {
  rocket: file(new URL('./assets/rocket.glb', import.meta.url)),
  valley: file(new URL('./assets/valley.svg', import.meta.url)),
  poster: file(new URL('./assets/poster.svg', import.meta.url)),
};

/** A small two-flat floor drawn with the floor-plan editor: walls, doors, windows, rooms and apartments. */
function flats() {
  const wall = (id, a, b, thickness = 0.12) => ({ id, a, b, thickness });
  const door = (wall, offset, width = 0.9) => ({ type: 'door', wall, offset, width });
  const win = (wall, offset, width = 1.4) => ({ type: 'window', wall, offset, width });
  const room = (name, apartment, anchor) => ({ name, apartment, anchor });
  const put = (item, x, z, rotation = 0) => ({ item, position: [x, z], rotation });
  return {
    apartments: [{ id: 'a1', name: 'Apartment 1 · شقة', color: '#5c9ded' }, { id: 'a2', name: 'Apartment 2 · شقة', color: '#66bb6a' }],
    levels: [{
      id: 'ground',
      name: 'Ground floor · الأرضي',
      walls: [
        wall('n', [0, 0], [12, 0], 0.25), wall('e', [12, 0], [12, 8], 0.25), wall('s', [12, 8], [0, 8], 0.25), wall('w', [0, 8], [0, 0], 0.25),
        wall('c1', [5, 0], [5, 8], 0.2), wall('c2', [7, 0], [7, 8], 0.2), wall('p1', [0, 4.5], [5, 4.5]), wall('p2', [7, 4.5], [12, 4.5]),
      ],
      openings: [
        door('s', 6, 1.4), door('c1', 2), door('c2', 2), door('p1', 2.5), door('p2', 2.5),
        win('n', 2.5), win('n', 9.5), win('w', 1.7), win('s', 9.5), win('s', 2.5),
      ],
      furniture: [
        put('rug', 1.9, 2.9, 90), put('sofa', 0.575, 2.9, 270), put('coffee-table', 1.7, 2.9, 90), put('tv-unit', 4.7, 3.4, 90), put('plant', 4.5, 0.5),
        put('double-bed', 1.175, 6.3, 270), put('nightstand', 0.325, 5.2, 270), put('nightstand', 0.325, 7.4, 270), put('wardrobe', 4.6, 6.3, 90),
        put('dining-table', 9.3, 2.2), put('chair', 8.9, 1.55), put('chair', 9.7, 1.55), put('chair', 8.9, 2.85, 180), put('chair', 9.7, 2.85, 180),
        put('fridge', 11.525, 0.55, 90), put('stove', 11.575, 1.2, 90), put('sink', 11.575, 1.9, 90), put('counter', 11.575, 2.9, 90),
        put('single-bed', 10.825, 5.2, 90), put('desk', 10.8, 7.55, 180), put('chair', 10.8, 6.95),
      ],
      rooms: [
        room('Living · معيشة', 'a1', [2.5, 2]), room('Bedroom · نوم', 'a1', [2.5, 6]),
        room('Living · معيشة', 'a2', [9.5, 2]), room('Bedroom · نوم', 'a2', [9.5, 6]), room('Hall · مدخل', null, [6, 4]),
      ],
    }],
  };
}

export function sampleScene() {
  return {
    type: 'mudtail-xr-scene',
    version: 1,
    title: 'MudTail XR sample',
    start: 'courtyard',
    assets: [
      { id: 'rocket', kind: 'model', format: 'glb', name: 'rocket.glb', src: ASSETS.rocket },
      { id: 'valley', kind: 'panorama', name: 'valley.svg', src: ASSETS.valley },
      { id: 'poster', kind: 'image', name: 'poster.svg', src: ASSETS.poster },
    ],
    scenes: [
      {
        id: 'courtyard',
        title: 'Courtyard · الفناء',
        environment: { background: '#1d2b45', ground: { size: 30, color: '#2f3e46' }, sun: { azimuth: 35, elevation: 50, intensity: 2.4 } },
        camera: { mode: 'orbit', position: [3.6, 2.6, 6.2], target: [0, 1.2, 0] },
        nodes: [
          { id: 'rocket', type: 'model', name: 'Rocket', src: 'asset:rocket', fit: 2.4, position: [0, 0.3, 0] },
          { id: 'plinth', type: 'cylinder', name: 'Plinth', color: '#607d8b', position: [0, 0.15, 0], scale: [1.6, 0.3, 1.6] },
          { id: 'cube', type: 'box', name: 'Cube', color: '#f9a825', position: [-2, 0.4, 0.9], rotation: [0, 30, 0], scale: [0.8, 0.8, 0.8], action: { type: 'info', title: 'A cube', text: 'Any object can show information when it is clicked, tapped or pointed at with a VR controller.' } },
          { id: 'ball', type: 'sphere', name: 'Metal ball', color: '#cfd8dc', metalness: 0.9, roughness: 0.2, position: [1.9, 0.45, 1.3], scale: [0.9, 0.9, 0.9] },
          { id: 'heading', type: 'text', name: 'Heading', text: 'MudTail XR', size: 0.42, billboard: true, position: [0, 3.35, 0] },
          { id: 'poster', type: 'image', name: 'Poster', src: 'asset:poster', width: 2, position: [-3.1, 1.6, -1.2], rotation: [0, 40, 0] },
          {
            id: 'panel', type: 'panel', name: 'About this scene', width: 2.2, height: 1.5, position: [3, 1.55, -0.9], rotation: [0, -38, 0],
            html: '<h2>About</h2><p>This panel is <strong>HTML</strong> in a 3D scene.</p><ul><li>Orbit, walk or fly</li><li>Click the dots to move between scenes</li></ul><p dir="rtl" lang="ar">هذه اللوحة بالعربية أيضاً، من اليمين إلى اليسار.</p>',
          },
          { id: 'to-valley', type: 'hotspot', name: 'To the valley', label: 'The valley · الوادي', position: [1.4, 1.5, 2.1], action: { type: 'scene', target: 'valley' } },
        ],
      },
      {
        id: 'valley',
        title: 'Valley (360°) · الوادي',
        environment: { panorama: 'asset:valley', ground: { visible: false }, sun: { shadows: false } },
        camera: { mode: 'look', position: [0, 1.6, 0], target: [0, 1.6, -1] },
        nodes: [
          { id: 'back', type: 'hotspot', name: 'Back', label: 'Back · رجوع', position: [0, 1.2, -4], size: 0.35, action: { type: 'scene', target: 'courtyard' } },
          { id: 'sun', type: 'hotspot', name: 'Sunset', label: 'What is this?', color: '#40c4ff', position: [2.4, 1.9, -3.4], size: 0.3, action: { type: 'info', title: 'A drawn panorama', text: 'An equirectangular (2:1) picture wrapped around the viewer. Drag to look around; in a headset, turn your head.' } },
        ],
      },
      {
        id: 'flats',
        title: 'Two apartments · شقتان',
        environment: { ground: { size: 40, color: '#37474f' } },
        camera: { mode: 'orbit', position: [6, 13, 16], target: [6, 0, 4] },
        building: flats(),
      },
    ],
  };
}

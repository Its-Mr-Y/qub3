// QUB3 shared game rules: data, flight physics, world generation and AI pilots.
// Loaded by the browser (window.QUB3) and by the server (require('./shared')(THREE)).
(function (root, factory) {
  if (typeof module === 'object' && module.exports) module.exports = factory;
  else root.QUB3 = factory(root.THREE);
})(typeof self !== 'undefined' ? self : this, function (T) {
  'use strict';
  const clamp = (x, a, b) => (x < a ? a : x > b ? b : x),
    lerp = (a, b, t) => a + (b - a) * t;
  const HULLS = {
    interceptor: {
      name: 'Interceptor',
      blurb: 'Fast flanker. Light hull, hard to pin down.',
      lore: 'Pilots who dislike long goodbyes favor this hull. The burst of speed usually ends the conversation.',
      hp: 480,
      sh: 320,
      spd: 92,
      turn: 3.0,
      r: 3.1,
      size: 0.85,
    },
    recon: {
      name: 'Recon',
      blurb: 'Stealth hunter. Cloaks, locks on fast, strikes first.',
      lore: 'Patient pilots let the other ship look away first. The quiet approach gives them time to choose their opening.',
      hp: 520,
      sh: 340,
      spd: 88,
      turn: 2.85,
      r: 3.3,
      size: 0.88,
    },
    fighter: {
      name: 'Fighter',
      blurb: 'Balanced dogfighter. The backbone of a wing.',
      lore: 'Wing pilots trust a hull that can stay in the fight and keep firing when the moment comes. It rarely needs an introduction.',
      hp: 700,
      sh: 450,
      spd: 76,
      turn: 2.35,
      r: 3.8,
      size: 1,
    },
    engineer: {
      name: 'Engineer',
      blurb: 'Builder. Deploys a turret that guards an area and repairs allies.',
      lore: 'Practical crews bring something that can hold a position after they move on. A turret makes a useful coworker.',
      hp: 760,
      sh: 500,
      spd: 70,
      turn: 2.1,
      r: 4.2,
      size: 1.15,
    },
    lancer: {
      name: 'Lancer',
      blurb: 'Long-range gunship. Siege Mode trades speed for harder hits from afar.',
      lore: 'Its pilots prefer a clear lane and a target with somewhere else to be. They trade movement for a shot worth taking.',
      hp: 820,
      sh: 520,
      spd: 64,
      turn: 1.95,
      r: 4.6,
      size: 1.2,
    },
    frigate: {
      name: 'Command Frigate',
      blurb: 'Slow and heavy. Repairs allies within 120 m.',
      lore: 'Crews that watch the rest of the wing choose the heavy hull. Nearby pilots tend to remember who kept them patched up.',
      hp: 1200,
      sh: 700,
      spd: 56,
      turn: 1.6,
      r: 5.2,
      size: 1.25,
    },
    harpoon: {
      name: 'Harpoon',
      blurb: 'Catcher. Tethers a target and drags it in. Holds locks further out.',
      lore: 'Pursuit pilots get tired of watching targets pull away. A cable makes the remaining discussion much shorter.',
      hp: 740,
      sh: 460,
      spd: 72,
      turn: 2.2,
      r: 4.0,
      size: 1,
    },
    mirage: {
      name: 'Mirage',
      blurb: 'Illusionist. Splits into decoys. Locks on it take 30% longer.',
      lore: 'Pilots with unfinished business appreciate a little confusion. Someone else can work out which silhouette matters.',
      hp: 540,
      sh: 330,
      spd: 86,
      turn: 2.8,
      r: 3.3,
      size: 0.88,
    },
    aegis: {
      name: 'Aegis',
      blurb: 'Wall. Projects a barrier that stops enemy fire. Shields start recharging sooner.',
      lore: 'A patient pilot can make a wall useful in open space. The wing behind it gets a moment to finish its work.',
      hp: 900,
      sh: 650,
      spd: 60,
      turn: 1.8,
      r: 4.9,
      size: 1.25,
      rdelay: 3,
    },
    prism: {
      name: 'Prism',
      blurb: 'Shield cracker. Reads locked shields; Spectrum Shift adapts shot damage.',
      lore: 'Its pilots read a shield before committing to the shot. Sometimes the best answer is to change the kind of question.',
      hp: 680,
      sh: 480,
      spd: 78,
      turn: 2.4,
      r: 3.7,
      size: 1,
    },
    sapper: {
      name: 'Sapper',
      blurb: 'Ambusher. Lays proximity mines and spots enemy mines from twice as far.',
      lore: 'Careful pilots leave a problem where the pursuit is likely to pass. They keep an equally careful eye on what others leave behind.',
      hp: 760,
      sh: 480,
      spd: 68,
      turn: 2.05,
      r: 4.2,
      size: 1,
    },
    breaker: {
      name: 'Breaker',
      blurb: 'Disruptor. EMP ends enemy skills. EMP and Tether effects on it are halved.',
      lore: 'Some crews prefer to interrupt a plan before it gets expensive. This hull gives them a direct way to do it.',
      hp: 720,
      sh: 520,
      spd: 74,
      turn: 2.25,
      r: 3.9,
      size: 1,
    },
    breacher: {
      name: 'Breacher',
      blurb: 'Battering ram. Charges into ships for hull damage. Takes half impact damage.',
      lore: 'Its pilots consider closing distance part of the argument. The reinforced hull is there for the reply.',
      hp: 980,
      sh: 420,
      spd: 66,
      turn: 1.9,
      r: 4.7,
      size: 1.2,
    },
    anchor: {
      name: 'Anchor',
      blurb: 'Skirmisher. Recalls to a beacon. Shields regenerate 15% faster.',
      lore: 'Pilots who plan their way out tend to live with their decisions longer. A beacon marks where the plan began.',
      hp: 600,
      sh: 380,
      spd: 84,
      turn: 2.7,
      r: 3.4,
      size: 0.9,
      regen: 1.15,
    },
    oracle: {
      name: 'Oracle',
      blurb: 'Scout. Marks nearby enemies. Allies within 300 m lock on 15% faster.',
      lore: 'Wing pilots value a clear report more than a dramatic entrance. This hull makes hiding less useful for everyone ahead.',
      hp: 660,
      sh: 500,
      spd: 74,
      turn: 2.25,
      r: 3.8,
      size: 1,
    },
    furnace: {
      name: 'Furnace',
      blurb: 'Heat fighter. Vents heat as a blast. +10% damage above 60% heat on either gun.',
      lore: 'Its crews know when a hot gun is still useful. When it is time to cool down, the surrounding ships hear about it.',
      hp: 820,
      sh: 440,
      spd: 66,
      turn: 1.95,
      r: 4.4,
      size: 1.15,
    },
  };
  // hulls a brand-new pilot can pick from; the rest are unlocked in the hangar
  const STARTERS = ['fighter']; // every new pilot starts in the Fighter
  // damage types: l = laser, k = kinetic, x = explosive
  const DT = ['l', 'k', 'x'],
    DTNAME = { l: 'Laser', k: 'Kinetic', x: 'Explosive' };
  const WEAPONS = {
    // each weapon has a job: autocannon shreds up close, rockets sit in the middle, laser and mag driver reach far (the mag driver slowest of all)
    // beam: a continuous hitscan beam while fire is held. rof is its damage tick (dmg per tick), range its reach; spd/life only drive Engineer turret bolts
    laser: {
      name: 'Pulse Laser',
      type: 'Laser',
      blurb: 'Long-range continuous beam. Hits instantly while held, lighter damage.',
      dmg: 17,
      mix: { l: 1, k: 0, x: 0 },
      rof: 0.1,
      spd: 700,
      life: 1.22,
      heat: 0.038,
      spread: 0,
      col: 0x9ff4ff,
      size: 0.35,
      beam: true,
      range: 850,
    },
    kinetic: {
      name: 'Autocannon',
      type: 'Kinetic',
      blurb: 'Short-range shredder. Huge damage up close, useless far out.',
      dmg: 50,
      mix: { l: 0, k: 1, x: 0 },
      rof: 0.115,
      spd: 560,
      life: 0.68,
      heat: 0.05,
      spread: 0.01,
      col: 0xffd27a,
      size: 0.5,
    },
    rocket: {
      name: 'Rocket Pods',
      type: 'Explosive',
      blurb: 'Medium-range rockets that burst near the target, and home in once you lock on.',
      dmg: 160,
      mix: { l: 0, k: 0, x: 1 },
      rof: 0.52,
      spd: 280,
      life: 2.15,
      heat: 0.12,
      spread: 0.004,
      col: 0xff8a3d,
      size: 0.9,
      splash: 10,
      rocket: true,
    },
    mag: {
      name: 'Mag Driver',
      type: 'Mixed',
      blurb: 'Longest range, slowest fire. Heavy slugs deal equal parts laser, kinetic and explosive damage.',
      dmg: 330,
      mix: { l: 1 / 3, k: 1 / 3, x: 1 / 3 },
      rof: 1.15,
      spd: 1400,
      life: 0.75,
      heat: 0.2,
      spread: 0,
      col: 0xc9a2ff,
      size: 0.45,
    },
    flak: {
      name: 'Scatter Flak',
      type: 'Kinetic',
      blurb: 'Close-range 6-pellet scattergun. Devastating burst inside 350m.',
      dmg: 28,
      pellets: 6,
      mix: { l: 0, k: 1, x: 0 },
      rof: 0.72,
      spd: 620,
      life: 0.58,
      heat: 0.16,
      spread: 0.055,
      col: 0xffb85c,
      size: 0.42,
    },
    plasma: {
      name: 'Plasma Mortar',
      type: 'Explosive',
      blurb: 'Heavy superheated plasma orbs with wide splash damage that melts shields.',
      dmg: 195,
      mix: { l: 0.35, k: 0, x: 0.65 },
      rof: 0.88,
      spd: 340,
      life: 1.85,
      heat: 0.17,
      spread: 0.012,
      col: 0xff4db8,
      size: 1.05,
      splash: 18,
    },
    arc: {
      name: 'Arc Emitter',
      type: 'Laser',
      blurb: 'High-velocity arc bolts that chain lightning to 2 nearby enemies on impact.',
      dmg: 44,
      mix: { l: 0.85, k: 0.15, x: 0 },
      rof: 0.24,
      spd: 920,
      life: 0.85,
      heat: 0.065,
      spread: 0.008,
      col: 0x3cf0ff,
      size: 0.44,
      chain: { jumps: 2, range: 180, falloff: 0.65 },
    },
    gatling: {
      name: 'Rotary Gatling',
      type: 'Kinetic',
      blurb: 'Ultra-high fire rate kinetic stream built for sustained boss DPS.',
      dmg: 24,
      mix: { l: 0, k: 1, x: 0 },
      rof: 0.058,
      spd: 660,
      life: 0.64,
      heat: 0.022,
      spread: 0.024,
      col: 0xffe484,
      size: 0.32,
    },
    medbeam: {
      name: 'Nanite Repair Beam',
      type: 'Support',
      blurb:
        'Continuous nanite beam that restores ally shields and hull (scales with MND & Healing Tree), or disrupts hostiles.',
      dmg: 10,
      heal: 22,
      mix: { l: 1, k: 0, x: 0 },
      rof: 0.12,
      spd: 750,
      life: 1.0,
      heat: 0.032,
      spread: 0,
      col: 0x4cffb0,
      size: 0.4,
      beam: true,
      range: 750,
    },
  };
  const SHIELDS = {
    refractor: {
      name: 'Refractor Shield',
      type: 'Laser',
      blurb: '70% laser resist, 15% to the rest.',
      res: { l: 0.7, k: 0.15, x: 0.15 },
    },
    deflector: {
      name: 'Deflector Shield',
      type: 'Kinetic',
      blurb: '70% kinetic resist, 15% to the rest.',
      res: { l: 0.15, k: 0.7, x: 0.15 },
    },
    blast: {
      name: 'Blast Shield',
      type: 'Explosive',
      blurb: '70% explosive resist, 15% to the rest.',
      res: { l: 0.15, k: 0.15, x: 0.7 },
    },
    adaptive: {
      name: 'Adaptive Shield',
      type: 'Balanced',
      blurb: '33% resist to every damage type.',
      res: { l: 0.33, k: 0.33, x: 0.33 },
    },
  };
  // paints: keep existing indices stable (saved loadouts point at them), only append
  const PAINTS = [
    ['Ion white', '#dfe6ec'],
    ['Hazard', '#f0ae2e'],
    ['Cobalt', '#3f6fd8'],
    ['Crimson', '#c4313b'],
    ['Moss', '#5d8a48'],
    ['Graphite', '#575d67'],
    ['Gunmetal', '#2c3139'],
    ['Jet', '#15181d'],
    ['Sand', '#c9b38a'],
    ['Rust', '#a0522d'],
    ['Tangerine', '#f2762e'],
    ['Canary', '#f5d63d'],
    ['Lime', '#8fd14f'],
    ['Jade', '#2fa37a'],
    ['Teal', '#1f8f99'],
    ['Sky', '#6cc3f0'],
    ['Navy', '#1f3263'],
    ['Violet', '#7a4fd1'],
    ['Orchid', '#c05fc8'],
    ['Rose', '#f07aa0'],
    ['Plum', '#5e2a4f'],
    ['Bone', '#e8dcc0'],
  ];
  // engine glow colours
  const ENGINES = [
    ['Afterburn', '#ffd6a0'],
    ['Ion blue', '#7fd8ff'],
    ['Plasma pink', '#ff7ad9'],
    ['Toxic green', '#9dff6a'],
    ['White hot', '#ffffff'],
    ['Ember red', '#ff6a3d'],
    ['Violet', '#b48cff'],
    ['Gold', '#ffd23d'],
  ];
  const PAINT_TIERS = [
    ['Mk I', 'Common', '#A3A3A3', 55],
    ['Mk II', 'Uncommon', '#4CCB65', 28],
    ['Mk III', 'Rare', '#549DFF', 12],
    ['Mk IV', 'Epic', '#B781FF', 4],
    ['Mk V', 'Legendary', '#FFAE42', 1],
  ];
  const PAINT_CASES = {
    mineralCase: ['Mineral', 'Dock Primer', 'Copper Oxide', 'Pyrene Glass', 'Black Rim Opal', 'Solar Flare'],
    pearlCase: ['Pearl', 'Shell Chalk', 'Reed Enamel', 'Haven Pearl', 'Moon Abalone', 'Leviathan Pearl'],
    salvageCase: ['Salvage', 'Hull Undercoat', 'Salvager Olive', 'Cobalt Squadron', 'Hunter Dazzle', 'Crownfire'],
  };
  const caseColors = {
    mineralCase: ['#79838a', '#ac6747', '#db644a', '#7348ad', '#422632'],
    pearlCase: ['#c8c5b5', '#729575', '#45aaa1', '#9976bc', '#47788d'],
    salvageCase: ['#71808c', '#6a723f', '#4475b8', '#7d628c', '#302f44'],
  };
  // Roughness and metalness diverge in two directions as rarity rises. Material
  // profiles are shared across colors so a fleet only needs ten paint materials.
  const surfaces = {
    matte: [
      ['Eggshell', 0.55, 0.13],
      ['Satin matte', 0.66, 0.09],
      ['Powder coat', 0.78, 0.05],
      ['Ceramic matte', 0.89, 0.02],
      ['Velvet ceramic', 0.98, 0.0],
    ],
    metal: [
      ['Satin alloy', 0.53, 0.24],
      ['Brushed alloy', 0.43, 0.41],
      ['Burnished metal', 0.32, 0.59],
      ['Polished metal', 0.22, 0.76],
      ['Mirror alloy', 0.13, 0.92],
    ],
  };
  const FINISHES = {};
  const casePools = Object.fromEntries(Object.keys(PAINT_CASES).map(k => [k, PAINT_TIERS.map(() => [])]));
  function addPaint(key, name, color, family, tier, surface) {
    const [finishName, roughness, metalness] = surfaces[surface][tier];
    FINISHES[key] = { name, tier, family, index: PAINTS.length, surface, finishName, roughness, metalness };
    PAINTS.push([name, color, key]);
    if (family) casePools[family][tier].push(key);
  }
  // These original entries and the stencil occupy saved indices 22 through 37.
  const originalSurfaces = {
    mineralCase: ['matte', 'metal', 'metal', 'metal', 'metal'],
    pearlCase: ['matte', 'matte', 'metal', 'metal', 'metal'],
    salvageCase: ['matte', 'matte', 'metal', 'matte', 'metal'],
  };
  for (const [family, names] of Object.entries(PAINT_CASES)) {
    names.slice(1).forEach((name, tier) => {
      const key = family + (tier + 1);
      addPaint(key, name, caseColors[family][tier], family, tier, originalSurfaces[family][tier]);
      FINISHES[key].patterned = tier >= 2;
    });
  }
  addPaint('squadStencil', 'Hunter chevron stencil', '#424f68', null, 3, 'matte');
  FINISHES.squadStencil.patterned = true;
  PAINTS[FINISHES.squadStencil.index][0] = 'Hunter Chevron';
  // Append new colors in catalog order. The item key and palette index both persist in saves.
  const newPaints = [
    [
      // Mk I
      ['saltFog', 'Salt Fog', '#b5bcb7', 'pearlCase', 'matte'],
      ['claySlip', 'Clay Slip', '#bb826e', 'mineralCase', 'matte'],
      ['spruceDust', 'Spruce Dust', '#668778', 'salvageCase', 'matte'],
      ['fadedIris', 'Faded Iris', '#9388ad', 'pearlCase', 'matte'],
      ['tinBlue', 'Tin Blue', '#748ba4', 'salvageCase', 'metal'],
      ['pennyRed', 'Penny Red', '#ad5b44', 'mineralCase', 'metal'],
      ['brassShaving', 'Brass Shaving', '#aa925f', 'salvageCase', 'metal'],
      ['seaGlass', 'Sea Glass', '#6ca7a5', 'pearlCase', 'metal'],
    ],
    [
      // Mk II
      ['saffronDust', 'Saffron Dust', '#d89c39', 'mineralCase', 'matte'],
      ['orchardPlum', 'Orchard Plum', '#92516f', 'pearlCase', 'matte'],
      ['dryLichen', 'Dry Lichen', '#9da66a', 'salvageCase', 'matte'],
      ['stormSlate', 'Storm Slate', '#475d76', 'salvageCase', 'matte'],
      ['riverNickel', 'River Nickel', '#8ea8b7', 'pearlCase', 'metal'],
      ['malachiteWire', 'Malachite Wire', '#299b78', 'mineralCase', 'metal'],
      ['roseCopper', 'Rose Copper', '#ce827c', 'mineralCase', 'metal'],
      ['weldBlue', 'Weld Blue', '#476cc7', 'salvageCase', 'metal'],
    ],
    [
      // Mk III
      ['kilnVermilion', 'Kiln Vermilion', '#e85232', 'mineralCase', 'matte'],
      ['tidalInk', 'Tidal Ink', '#224e68', 'pearlCase', 'matte'],
      ['violetAsh', 'Violet Ash', '#826798', 'salvageCase', 'matte'],
      ['celadonShell', 'Celadon Shell', '#b1d7b4', 'pearlCase', 'matte'],
      ['blueTitanium', 'Blue Titanium', '#317ab3', 'salvageCase', 'metal'],
      ['sulfurGold', 'Sulfur Gold', '#c0ab38', 'mineralCase', 'metal'],
      ['abaloneRose', 'Abalone Rose', '#ce759f', 'pearlCase', 'metal'],
      ['oxidizedTurquoise', 'Oxidized Turquoise', '#25adab', 'mineralCase', 'metal'],
    ],
    [
      // Mk IV
      ['basaltNight', 'Basalt Night', '#313747', 'mineralCase', 'matte'],
      ['anemonePink', 'Anemone Pink', '#e04a91', 'pearlCase', 'matte'],
      ['signalOchre', 'Signal Ochre', '#dc8824', 'salvageCase', 'matte'],
      ['glacierMilk', 'Glacier Milk', '#c2dee3', 'pearlCase', 'matte'],
      ['amethystFoil', 'Amethyst Foil', '#9762da', 'mineralCase', 'metal'],
      ['petrolSteel', 'Petrol Steel', '#287b86', 'salvageCase', 'metal'],
      ['coralSilver', 'Coral Silver', '#e9afa3', 'pearlCase', 'metal'],
      ['moltenTopaz', 'Molten Topaz', '#eea348', 'mineralCase', 'metal'],
    ],
    [
      // Mk V
      ['eclipseCarbon', 'Eclipse Carbon', '#292a35', 'salvageCase', 'matte'],
      ['ultramarinePorcelain', 'Ultramarine Porcelain', '#354bc5', 'mineralCase', 'matte'],
      ['redTide', 'Red Tide', '#bc2849', 'pearlCase', 'matte'],
      ['lunarKaolin', 'Lunar Kaolin', '#e4dfd3', 'mineralCase', 'matte'],
      ['coronaGold', 'Corona Gold', '#efbf55', 'mineralCase', 'metal'],
      ['deepwaterChrome', 'Deepwater Chrome', '#399ab4', 'pearlCase', 'metal'],
      ['heliotropeChrome', 'Heliotrope Chrome', '#b367d8', 'salvageCase', 'metal'],
      ['palladiumIce', 'Palladium Ice', '#c3d3df', 'salvageCase', 'metal'],
    ],
  ];
  newPaints.forEach((rows, tier) => {
    for (const [key, name, color, family, surface] of rows) addPaint(key, name, color, family, tier, surface);
  });
  ENGINES.push(['Hunter Amber', '#ffa347', 'hunterGlow']);
  function rollPaint(family, random = Math.random) {
    if (!Object.hasOwn(PAINT_CASES, family)) return null;
    let roll = random() * 100;
    for (const [tier, entry] of PAINT_TIERS.entries()) {
      roll -= entry[3];
      if (roll < 0 || tier === PAINT_TIERS.length - 1) {
        const pool = casePools[family][tier];
        return pool[Math.floor(random() * pool.length)];
      }
    }
    return null;
  }
  const TIERS = [
    [0, 'Bronze', '#c08a55'],
    [1100, 'Silver', '#b9c4ce'],
    [1300, 'Gold', '#e8c45c'],
    [1500, 'Diamond', '#93b9ff'],
    [1700, 'Qubite', '#b48cff'],
  ];
  const tier = r => {
    let t = TIERS[0];
    for (const x of TIERS) if (r >= x[0]) t = x;
    return t;
  };
  const NAMES = [
    'Cask',
    'Bracken',
    'Tallow',
    'Grit',
    'Dredge',
    'Basalt',
    'Fennec',
    'Petrel',
    'Thistle',
    'Rook',
    'Quill',
    'Marrow',
    'Gyro',
    'Noct',
    'Sable',
    'Mako',
    'Cinder',
    'Lumen',
    'Corvid',
    'Brineback',
    'Scrapjaw',
    'Halcyon',
    'Isotope',
    'Juniper Vance',
    'Static Saint',
    'Ember Quist',
    'Paxton Rho',
    'Ion Moth',
    'Slagwright',
    'Kestrel-9',
    'Fathom',
    'Vesper Kade',
    'Nine Lives',
    'Hollowpoint',
    'Volt Annie',
    'Wraithmoth',
    'Ozymand',
    'Sunder',
    'Zero Point',
    'Vexa',
    'Bilgewater',
    'Gristle',
    'Sootfoot',
    'Lanternjaw',
    'Pockets',
    'Driftwood',
    'Mudlark',
    'Cobble',
    'Skiff',
    'Tinpot',
    'Hobnail',
    'Grubstake',
    'Wicker',
    'Snapline',
    'Longhaul',
    'Crowbar',
    'Peppercorn',
    'Scuttle',
    'Burnside',
    'Ashcan',
    'Hatchet',
    'Nightjar',
    'Smokestack',
    'Jawbreaker',
    'Mothball',
    'Brisket',
    'Tumbler',
    'Gravel',
    'Halfpint',
    'Lodestar',
    'Chalk',
    'Quarry',
    'Pilchard',
    'Bramble',
    'Ozone',
    'Kettle',
    'Saltlick',
    'Fogbank',
    'Slowpoke',
    'Dustdevil',
    'Gumshoe',
    'Jackstraw',
    'Riptide',
    'Muskeg',
    'Pewter',
    'Larkspur',
    'Copperhead',
    'Overtime',
    'Pothole',
    'Whiskers',
    'Dogwatch',
    'Buttercup',
    'Wishbone',
    'Tadpole',
    'Underdog',
    'Mags Tolliver',
    'Dot Calloway',
    'Rennie Hask',
    'Ostra Bell',
    'Tuck Merrow',
    'Big Ludo',
    'Auntie Flux',
    'Old Pell',
    'Wren Okafor',
    'Benny Ashdown',
    'Ida Kroll',
    'Nell Pemberton',
    'Moss Abernathy',
    'Pip Halloran',
    'Fen Rourke',
    'Wobble-7',
    'Lot-44',
    'Bay-12',
    'Rig-6',
    'Mule-3',
    'Hopper-21',
    'Spoke-5',
    'Ferret-2',
    'Krill-40',
    'Yard-9',
  ];
  const DEFLO = {
    hull: 'fighter',
    wep: 'laser',
    wep2: 'laser',
    shd: 'adaptive',
    paint: 2,
    trim: 6,
    gearPaint: -1,
    eng: 0,
  };
  // gun mounts in voxel units: primary (wings), secondary (belly/nose); mirrored left/right
  const GUNS = {
      interceptor: [8, -2, -8],
      recon: [6, -2, -10],
      fighter: [12, 0, -12],
      engineer: [8, -2, -8],
      lancer: [4, 0, -14],
      frigate: [10, 6, -10],
      harpoon: [12, -2, -2],
      mirage: [10, 0, -8],
      aegis: [12, 0, -12],
      prism: [10, -2, 0],
      sapper: [12, -2, -6],
      breaker: [6, -2, -12],
      breacher: [12, -2, -8],
      anchor: [8, -2, -2],
      oracle: [10, 0, 2],
      furnace: [12, -2, 0],
    },
    GUNS2 = {
      interceptor: [2, -2, -16],
      recon: [0, -2, -20],
      fighter: [6, -2, -10],
      engineer: [2, -2, -14],
      lancer: [0, 0, -30],
      frigate: [6, -4, -18],
      harpoon: [0, 0, -24],
      mirage: [0, 0, -20],
      aegis: [0, -6, -22],
      prism: [0, 0, -22],
      sapper: [0, -2, -20],
      breaker: [0, -2, -20],
      breacher: [0, -6, -12],
      anchor: [0, -2, -18],
      oracle: [0, -2, -16],
      furnace: [0, -2, -22],
    };
  // flight tuning: side/vertical thrust as a share of top speed, how quickly velocity reaches its target, reverse throttle limit
  const THRUST = 0.7,
    ACCEL = 3.2,
    THR_MIN = -0.45,
    BRAKE_RATE = 0.6,
    BOOST_RECOVERY = 0.8;
  const RAM_MIN = 25,
    RAM_K = 2.2,
    massOf = s => (s.capital ? 1000000 : HULLS[s.lo.hull].hp),
    VOX = 0.21,
    RING = { R: 81, r: 13 },
    ARENA = 1000,
    RESPAWN = 6,
    LOADOUT_TIME = 10,
    COUNTDOWN = 3,
    STEP = 1 / 60; // STEP: fixed flight step shared by client prediction and server
  const PROJECTS = {
    collector: {
      name: 'Haven collector',
      where: 'Haven → Hub',
      risk: 'Safe space',
      text: 'Craft and fit a tool, then bring 3 fish home to the Hub station.',
      needs: { crafted: 1, fitted: 1, fish: 3 },
    },
    salvager: {
      name: 'Drift expedition',
      where: 'Drift → Hub',
      risk: 'Pirates; items kept on death',
      text: 'Extract loot from 2 hacks in the Drift and unload 8 salvage materials at the Hub.',
      needs: { hacks: 2, salvage: 8 },
    },
    arena: {
      name: 'Arena regular',
      where: 'Arena practice or team queue',
      risk: 'No item loss; practice is unranked',
      text: 'Finish 2 team matches. Each needs 60 seconds of active flight and 200 damage or a capture. Trials and duels do not count.',
      needs: { arena: 2 },
    },
  };
  const MODES = {
    solo: {
      name: 'Ranked 1v1',
      blurb: 'Two human pilots. First to 5 kills; 5-minute limit. No bots.',
      score: 5,
      time: 300,
      kill: 1,
    },
    duel: {
      name: 'Hub duel',
      blurb: 'Private, unranked duel. First to 3 kills; 3-minute limit. No rewards or item loss.',
      score: 3,
      time: 180,
      kill: 1,
    },
    tdm: { name: 'Team Deathmatch', blurb: 'First wing to 15 kills.', score: 15, time: 360, kill: 1 },
    dom: {
      name: 'Domination',
      blurb: 'Hold beacons to score points. First to 300 points wins.',
      score: 300,
      time: 480,
      kill: 5,
    },
  };
  const BEACONS = [
      { n: 'A', p: [-600, 40, 60] },
      { n: 'B', p: [0, 0, 0] },
      { n: 'C', p: [600, -40, -60] },
    ],
    BEACON_R = 70;
  // economy: what things cost, what you start with, and upgrades (shared by every ship)
  // everything is bought with credits (the Fighter, Pulse Laser and Adaptive Shield come free)
  const PRICES = {
    hull: {
      interceptor: 1650,
      recon: 2000,
      fighter: 0,
      engineer: 2000,
      lancer: 2000,
      frigate: 1650,
      harpoon: 2000,
      mirage: 2000,
      aegis: 2200,
      prism: 2000,
      sapper: 2000,
      breaker: 2200,
      breacher: 2200,
      anchor: 2000,
      oracle: 2200,
      furnace: 2000,
    },
    wep: { laser: 0, kinetic: 0, rocket: 0, mag: 0, flak: 0, plasma: 0, arc: 0, gatling: 0, medbeam: 0 },
    shd: { adaptive: 0, refractor: 700, deflector: 700, blast: 700 },
  };
  const UPGRADES = {
    hull: { name: 'Hull plating', blurb: '+5% hull per level (max 3). Inactive in ranked and practice.' },
    shield: { name: 'Shield emitters', blurb: '+5% shield per level (max 3). Inactive in ranked and practice.' },
    engine: {
      name: 'Engine tuning',
      blurb: '+3% speed and turn rate per level (max 3). Inactive in ranked and practice.',
    },
    cool: { name: 'Heat sinks', blurb: '-8% weapon heat per level (max 3). Inactive in ranked and practice.' },
  };
  const UP_MAX = 3,
    upCost = lvl => 350 * (lvl + 1);
  function reward(res, kills, assists, caps, practice) {
    const c = (res === 1 ? 250 : res === 0.5 ? 180 : 120) + kills * 20 + assists * 10 + caps * 15;
    return Math.round(practice ? c * 0.3 : c);
  }
  const has = (o, k) => Object.prototype.hasOwnProperty.call(o, k);
  const SKINS = ['frog', 'bee', 'strawberry', 'carrot', 'eggplant', 'pea-pod'];
  // Permanent pilot unlocks, separate from tradable Workshop inventory.
  const TRAIL_RECIPES = Object.fromEntries(
    [
      ['ionBlue', 'Ion Blue', '#74dfff', '#2878ff'],
      ['signalRed', 'Signal Red', '#ff927e', '#f02d48'],
      ['arcGreen', 'Arc Green', '#acff9b', '#20bf6a'],
      ['sodiumAmber', 'Sodium Amber', '#ffdf86', '#fc851e'],
      ['irisViolet', 'Iris Violet', '#ebc6ff', '#9349ee'],
      ['xenonWhite', 'Xenon White', '#ffffff', '#a9c6d8'],
    ].map(([id, name, core, edge]) => [id, { name, core, edge, eng: 5, cost: { plate: 1 } }]),
  );
  const TRAILS = {
    ...TRAIL_RECIPES,
    ...Object.fromEntries(
      [
        ['slagShower', 'Slag Shower', 'cinder', '#ffe09b', '#ff6c32'],
        ['lanternShoal', 'Lantern Shoal', 'shoal', '#adffcf', '#20c9bf'],
        ['bitstream', 'Bitstream', 'bits', '#c6ff8a', '#45c991'],
        ['slipRings', 'Slip Rings', 'rings', '#bceeff', '#598aff'],
        ['victoryStitch', 'Victory Stitch', 'stitch', '#ffe69c', '#f05274'],
        ['rimAurora', 'Rim Aurora', 'aurora', '#8affdf', '#ac6afe'],
      ].map(([id, name, shape, core, edge]) => [id, { name, shape, core, edge }]),
    ),
  };
  function cleanLo(lo) {
    lo = Object.assign({}, DEFLO, lo && typeof lo === 'object' ? lo : {});
    const out = {};
    for (const [k, o] of [
      ['hull', HULLS],
      ['wep', WEAPONS],
      ['wep2', WEAPONS],
      ['shd', SHIELDS],
    ])
      out[k] = has(o, lo[k]) ? lo[k] : DEFLO[k];
    const ix = (v, n, d) => {
      v = Math.floor(+v);
      return Number.isFinite(v) && v >= 0 && v < n ? v : d;
    };
    out.skin = SKINS.includes(lo.skin) ? lo.skin : '';
    out.trail = typeof lo.trail === 'string' && has(TRAILS, lo.trail) ? lo.trail : '';
    out.paint = ix(lo.paint, PAINTS.length, 0);
    out.trim = ix(lo.trim, PAINTS.length, DEFLO.trim);
    out.gearPaint = Number.isInteger(lo.gearPaint) ? ix(lo.gearPaint, PAINTS.length, DEFLO.gearPaint) : DEFLO.gearPaint;
    out.eng = ix(lo.eng, ENGINES.length, 0);
    return out;
  }
  function cleanUp(up) {
    const o = {};
    for (const k in UPGRADES) o[k] = clamp(Math.floor(+(up && up[k])) || 0, 0, UP_MAX);
    return o;
  }
  function stats(lo, up, player = true) {
    const h = HULLS[lo.hull],
      u = cleanUp(up);
    return {
      hp: Math.round(h.hp * (1 + 0.05 * u.hull)),
      sh: Math.round(h.sh * (1 + 0.05 * u.shield)),
      spd: h.spd * (1 + 0.03 * u.engine) * (player ? 1.1 : 1),
      turn: h.turn * (1 + 0.03 * u.engine),
      heat: 1 - 0.08 * u.cool,
      dmg: 1,
      proj: 1,
      regen: 0.12 * (h.regen || 1),
      res: SHIELDS[lo.shd].res,
    };
  }
  // keep a loadout inside what the pilot owns
  function ownedLo(lo, owned, cosmetics = [], finishes = []) {
    lo = cleanLo(lo);
    if (!cosmetics.includes(lo.skin)) lo.skin = '';
    if (!owned.trails?.includes(lo.trail)) lo.trail = '';
    for (const field of ['paint', 'trim', 'gearPaint', 'eng']) {
      const item = (field === 'eng' ? ENGINES : PAINTS)[lo[field]]?.[2];
      if (item && !finishes.includes(item)) lo[field] = DEFLO[field];
    }
    for (const [k, cat] of [
      ['hull', 'hull'],
      ['wep', 'wep'],
      ['wep2', 'wep'],
      ['shd', 'shd'],
    ])
      if (!owned[cat].includes(lo[k])) lo[k] = owned[cat][0];
    return lo;
  }
  const wepOf = (lo, slot) => WEAPONS[slot ? lo.wep2 : lo.wep];
  // damage packet for one hit (k = fraction of a full hit, e.g. splash)
  function packet(lo, k, slot) {
    const w = wepOf(lo, slot),
      d = w.dmg * k;
    return { l: d * w.mix.l, k: d * w.mix.k, x: d * w.mix.x };
  }
  // shield that best resists a damage mix {l,k,x}
  function bestShield(mix) {
    let best = 'adaptive',
      bv = 1e9;
    for (const k in SHIELDS) {
      const r = SHIELDS[k].res,
        v = DT.reduce((x, t) => x + (mix[t] || 0) * (1 - r[t]), 0);
      if (v < bv - 1e-9) {
        bv = v;
        best = k;
      }
    }
    return best;
  }
  // shield soaks each damage type at its resistance; whatever gets past an empty shield hits the hull in full
  function absorb(s, pkt) {
    let hull = 0;
    for (const t of DT) {
      const a = pkt[t] || 0;
      if (a <= 0) continue;
      if (s.sh > 0) {
        const eff = a * (1 - s.st.res[t]);
        if (s.sh >= eff) {
          s.sh -= eff;
          continue;
        }
        const f = s.sh / eff;
        s.sh = 0;
        hull += a * (1 - f);
      } else hull += a;
    }
    s.hp -= hull;
    return hull;
  }
  // how much of a weapon's damage gets through a shield (1 = no resistance)
  function through(wep, shd) {
    const w = WEAPONS[wep],
      r = SHIELDS[shd].res;
    return DT.reduce((x, t) => x + w.mix[t] * (1 - r[t]), 0);
  }
  const dps = lo => {
    const a = WEAPONS[lo.wep],
      b = WEAPONS[lo.wep2];
    return a.dmg / a.rof + b.dmg / b.rof;
  };
  const wrange = (lo, slot) => {
    const w = wepOf(lo, slot);
    return w.beam ? w.range : w.spd * w.life;
  };
  // ---------- beams (Pulse Laser): instant along the aim; the server ticks damage at the weapon's rof while fire is held
  const BEAM_SPD = 1e6; // "shot speed" for aim and lead maths: a beam needs no lead
  const _bA = new T.Vector3(),
    _bB = new T.Vector3(),
    _bC = new T.Vector3(),
    _bOne = [null];
  // distance along the ray o + d*t (d unit) to the first rock it enters, or range. Same bodies hitsWorld tests for bolts.
  function beamWorld(o, d, range, rocks, mined) {
    let best = range;
    for (const a of rocks) {
      if (a.c && a.r) {
        _bC.subVectors(a.c, o);
        const t = _bC.dot(d);
        if (t < -a.r || t > best + a.r) continue;
        const perp = _bC.lengthSq() - t * t;
        if (perp > a.r * a.r) continue;
        if (!a.idx && !a.hubShape && !a.hubHalo && !a.hubBox) {
          const t0 = Math.max(0, t - Math.sqrt(a.r * a.r - perp));
          if (t0 < best) best = t0;
          continue;
        }
      } // plain sphere: exact
      // voxel rocks and Hub structures: segment test, then bisect to the entry point (~0.1 m at 850 m)
      _bOne[0] = a;
      _bA.copy(o).addScaledVector(d, best);
      if (!hitsWorld(_bA, _bOne, mined, o)) continue;
      let lo = 0,
        hi = best;
      for (let i = 0; i < 13; i++) {
        const m = (lo + hi) / 2;
        _bA.copy(o).addScaledVector(d, m);
        if (hitsWorld(_bA, _bOne, mined, o)) hi = m;
        else lo = m;
      }
      best = hi;
    }
    _bOne[0] = null;
    return best;
  }
  // first enemy ship the ray enters before maxT. posOf(ship) gives where to test it (the server's rewound position), or null to skip it.
  function beamSphere(o, d, center, radius, maxT) {
    _bB.subVectors(center, o);
    const along = _bB.dot(d),
      perp = _bB.lengthSq() - along * along;
    if (perp > radius * radius || along < -radius) return Infinity;
    const t = Math.max(0, along - Math.sqrt(Math.max(0, radius * radius - perp)));
    return t <= maxT ? t : Infinity;
  }
  function beamWall(o, d, wall, maxT) {
    const denom = d.dot(wall.n);
    if (Math.abs(denom) < 1e-9) return Infinity;
    const t = _bB.subVectors(wall.p, o).dot(wall.n) / denom;
    if (t < 0 || t > maxT) return Infinity;
    _bB.copy(o).addScaledVector(d, t).sub(wall.p);
    return Math.abs(_bB.dot(wall.r)) <= WL_W / 2 && Math.abs(_bB.dot(wall.u)) <= WL_H / 2 ? t : Infinity;
  }
  function beamShips(o, d, maxT, ships, team, self, posOf) {
    let best = maxT,
      hit = null;
    for (const s of ships) {
      if (s === self || !s.alive || s.team === team) continue;
      const p = posOf ? posOf(s) : s.pos;
      if (!p) continue;
      _bB.subVectors(p, o);
      const t = _bB.dot(d);
      if (t < -s.r || t > best + s.r) continue;
      const perp = _bB.lengthSq() - t * t;
      if (perp > s.r * s.r) continue;
      const t0 = Math.max(0, t - Math.sqrt(s.r * s.r - perp));
      if (t0 < best) {
        best = t0;
        hit = s;
      }
    }
    return { t: best, s: hit };
  }
  const skillOf = r => clamp((r - 700) / 1700, 0.08, 1);
  function expected(a, b) {
    return 1 / (1 + 10 ** ((b - a) / 400));
  }

  // seeded random
  function rng(seed) {
    let s = seed >>> 0;
    return () => {
      s = (s + 0x6d2b79f5) | 0;
      let t = Math.imul(s ^ (s >>> 15), 1 | s);
      t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
      return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
    };
  }
  // asteroid field: same seed gives the same field on server and every client
  function genRocks(seed) {
    const r = rng(seed),
      R = (a, b) => a + r() * (b - a),
      AV = 4.5,
      rocks = [];
    const ok = (c, rad) => {
      if (Math.abs(c.z) > 430 && Math.hypot(c.x, c.y) < 260) return false;
      if (Math.hypot(c.x, c.z) < RING.R + RING.r + rad + 30 && Math.abs(c.y) < RING.r + rad + 30) return false;
      for (const b of BEACONS)
        if (Math.hypot(c.x - b.p[0], c.y - b.p[1], c.z - b.p[2]) < rad + BEACON_R + 25) return false;
      for (const a of rocks) if (a.c.distanceTo(c) < a.r + rad + 35) return false;
      return c.length() + rad < ARENA - 40;
    };
    let tries = 0;
    while (rocks.length < 32 && tries++ < 3000) {
      const VR = r() < 0.18 ? R(8.5, 11) : R(2.5, 7.5),
        rad = VR * AV * 0.86;
      const c = new T.Vector3(R(-1, 1), R(-0.7, 0.7), R(-1, 1)).normalize().multiplyScalar(R(120, 920));
      if (!ok(c, rad)) continue;
      rocks.push({
        c,
        r: rad,
        VR,
        AV,
        ph: [R(0, 6), R(0, 6), R(0, 6)],
        tint: Math.floor(r() * 4),
        ore: r() < 0.5,
        rot: [R(0, 6), R(0, 6)],
        spin: [R(-0.04, 0.04), R(-0.04, 0.04)],
      });
    }
    return rocks;
  }

  // temp vectors (module private; callers must not rely on them across calls)
  const _v = new T.Vector3(),
    _d = new T.Vector3(),
    _f = new T.Vector3(),
    _a = new T.Vector3(),
    _w = new T.Vector3(),
    _t = new T.Vector3(),
    _o = new T.Vector3(),
    _n = new T.Vector3(),
    _l = new T.Vector3(),
    _c = new T.Vector3(),
    _r = new T.Vector3(),
    _rv = new T.Vector3(),
    _gv = new T.Vector3(),
    _gd = new T.Vector3(),
    _up = new T.Vector3(0, 1, 0),
    _q = new T.Quaternion(),
    _e = new T.Euler(),
    _m = new T.Matrix4();
  const fwdOf = (s, o) => o.set(0, 0, -1).applyQuaternion(s.q);
  function newShip(o) {
    const s = Object.assign(
      {
        pos: new T.Vector3(),
        vel: new T.Vector3(),
        q: new T.Quaternion(),
        av: new T.Vector3(),
        hp: 0,
        sh: 0,
        heat: 0,
        oh: false,
        fireT: 0,
        side: 1,
        heat2: 0,
        oh2: false,
        fireT2: 0,
        side2: 1,
        caps: 0,
        up: {},
        boostE: 1,
        boostCooldown: 0,
        free: 0,
        alive: false,
        respawn: 0,
        prot: 0,
        kills: 0,
        deaths: 0,
        assists: 0,
        dmgDone: 0,
        lastHit: -9,
        dmgBy: new Map(),
        tgt: null,
        thr: 0.8,
        boosting: false,
        engineOff: false,
        gravityCarry: false,
        gearDown: false,
        park: 0,
        spawnN: 0,
        cd: [0, 0, 0],
        flareT: 0,
        repT: 0,
        dashT: 0,
        ocT: 0,
        bwT: 0,
        lk: null,
        lkTo: null,
        lkT: 0,
        lockedN: 0,
        missileIn: false,
        ai: {
          t: 0,
          mode: 'attack',
          m: 0,
          err: new T.Vector3(),
          errT: 0,
          jink: new T.Vector3(),
          jT: 0,
          id: Math.random() * 9,
        },
      },
      o,
    );
    setLoadout(s, s.lo);
    return s;
  }
  function setLoadout(s, lo) {
    s.lo = cleanLo(lo);
    s.st = stats(s.lo, s.up, !!s.human);
    s.def = HULLS[s.lo.hull];
    s.r = s.def.r * s.def.size;
  }
  function spawnAt(s, rand, spot) {
    const z = s.team ? -520 : 520;
    if (spot) {
      const sp = spot.spread || 14;
      s.pos.set(
        spot.p[0] + (rand() * 2 - 1) * sp,
        spot.p[1] + (rand() * 2 - 1) * sp * 0.4,
        spot.p[2] + (rand() * 2 - 1) * sp * 0.5,
      );
      _m.lookAt(s.pos, _t.set(...spot.look), _up);
    } // a sector spot
    else {
      s.pos.set((rand() * 2 - 1) * 130, (rand() * 2 - 1) * 60, z + (rand() * 2 - 1) * 40);
      _m.lookAt(s.pos, _t.set(0, 0, 0), _up);
    }
    s.q.setFromRotationMatrix(_m);
    s.engineOff = false;
    s.gravityCarry = false;
    s.gearDown = false;
    s.park = 0;
    s.vel
      .set(0, 0, -1)
      .applyQuaternion(s.q)
      .multiplyScalar(s.st.spd * 0.6);
    s.av.set(0, 0, 0);
    s.hp = s.st.hp;
    s.sh = s.st.sh;
    s.heat = 0;
    s.oh = false;
    s.heat2 = 0;
    s.oh2 = false;
    s.fireT = 0;
    s.fireT2 = 0;
    s.side = 1;
    s.side2 = 1;
    skillReset(s);
    s.alive = true;
    s.prot = 2.5;
    s.boostE = 1;
    s.boostCooldown = 0;
    s.free = 0;
    s.thr = 0.8;
    if (spot && spot.stationary) {
      s.thr = 0;
      s.vel.set(0, 0, 0);
    }
    s.tgt = null;
    s.dmgBy.clear();
    s.spawnN++;
  }
  // weapons: one code path for the server (authoritative) and the client (prediction)
  function gunCool(s, dt) {
    s.fireT -= dt;
    s.fireT2 -= dt;
    s.heat = Math.max(0, s.heat - dt * 0.24);
    s.heat2 = Math.max(0, s.heat2 - dt * 0.24);
    if (s.oh && s.heat < 0.35) s.oh = false;
    if (s.oh2 && s.heat2 < 0.35) s.oh2 = false;
  }
  // fires if the gun is ready: writes muzzle position o and bolt velocity v, returns the weapon (or null)
  function gunFire(s, dir, slot, rand, o, v) {
    const w = wepOf(s.lo, slot);
    if (slot ? s.oh2 || s.fireT2 > 0 : s.oh || s.fireT > 0) return null;
    s.prot = 0;
    if (s.ckT > 0) {
      s.ckT = 0;
      s.ambT = AMB_T;
    }
    const g = GUNS[s.lo.hull];
    let side;
    const rof = s.ocT > 0 ? w.rof / OC_ROF : w.rof;
    if (slot) {
      s.fireT2 = Math.max(s.fireT2, -1 / 60) + rof;
      side = s.side2 = 1;
    } else {
      s.fireT = Math.max(s.fireT, -1 / 60) + rof;
      side = s.side = -1;
    }
    o.set(g[0] * side * VOX, g[1] * VOX, g[2] * VOX)
      .multiplyScalar(s.def.size)
      .applyQuaternion(s.q)
      .add(s.pos);
    v.copy(dir);
    if (w.spread) {
      v.x += (rand() * 2 - 1) * w.spread;
      v.y += (rand() * 2 - 1) * w.spread;
      v.z += (rand() * 2 - 1) * w.spread;
      v.normalize();
    }
    const sg = s.sgT > 0;
    v.multiplyScalar(w.spd * (sg ? SG_PROJ : 1)).add(s.vel);
    const h = s.ocT > 0 ? 0 : w.heat * s.st.heat * (sg ? SG_HEAT : 1);
    if (slot) {
      s.heat2 += h;
      if (s.heat2 >= 1) {
        s.heat2 = 1;
        s.oh2 = true;
      }
    } else {
      s.heat += h;
      if (s.heat >= 1) {
        s.heat = 1;
        s.oh = true;
      }
    }
    return w;
  }
  // aim from an input command (c[i..i+2]): must be a direction within AIMCONE of the nose, else the nose
  const AIMCONE = Math.cos(0.2); // room for lock-on aim assist (0.16 rad) plus one step of turning
  function cmdAim(s, c, i, out) {
    fwdOf(s, out);
    const x = c[i],
      y = c[i + 1],
      z = c[i + 2];
    if (!(Number.isFinite(x) && Number.isFinite(y) && Number.isFinite(z))) return out;
    const l = Math.hypot(x, y, z);
    if (l < 0.5 || l > 1.5) return out;
    const d = (out.x * x + out.y * y + out.z * z) / l;
    if (d < AIMCONE) return out;
    return out.set(x / l, y / l, z / l);
  }
  // a fire command's spread is seeded by its sequence number, so the client predicts the exact bolt the server fires
  const shotRand = (seq, slot) => rng(Math.imul(seq, 2654435761) ^ (slot ? 0x9e3779b9 : 0x85ebca6b));
  // ---------- skills: slot 0 flares, slot 1 repair kit, slot 2 the hull's own skill
  const SKILLS = {
    flare: {
      name: 'Flares',
      cd: 18,
      blurb: 'Breaks every lock on you and throws off incoming rockets. 3 s of lock immunity.',
    },
    repair: { name: 'Repair Kit', cd: 30, blurb: 'Restores 35% of your hull over 4 s.' },
    dash: { name: 'Afterburner Dash', cd: 12, blurb: '1 s at 2.6x speed. Close the gap or get clear.' },
    overcharge: { name: 'Overcharge', cd: 28, blurb: '6 s of 30% faster fire with no heat buildup.' },
    bulwark: {
      name: 'Bulwark',
      cd: 30,
      blurb: '6 s of 40% less damage, and 30% shields back for you and allies within 150 m.',
    },
    cloak: {
      name: 'Cloak',
      cd: 24,
      blurb: '6 s hidden: no markers or locks; bots lose you. Firing ends it: +30% shot damage for 1.5 s.',
    },
    deploy: {
      name: 'Deploy Turret',
      cd: 30,
      blurb: 'Drops a turret for 20 s that shoots enemies within 320 m and repairs allies within 90 m. One at a time.',
    },
    siege: {
      name: 'Siege Mode',
      cd: 20,
      blurb: '7 s: 70% slower, +45% damage, +35% shot speed and range, 40% less heat.',
    },
    tether: {
      name: 'Tether Line',
      cd: 22,
      blurb:
        'Tether a target ahead within 300 m for 4 s: pull, no boost/Dash, 60% top speed. You: 80% speed. Flares/Cloak break it.',
    },
    phantom: {
      name: 'Phantom Wing',
      cd: 26,
      blurb:
        '2 decoys for 6 s: one copies you, one mirrors you. Breaks locks; rockets follow a decoy. One hit destroys a decoy.',
    },
    wall: {
      name: 'Barrier Wall',
      cd: 28,
      blurb: 'A 40 m wall ahead of you for 6 s with 1,200 health. Enemy shots stop on it; your team shoots through.',
    },
    shift: {
      name: 'Spectrum Shift',
      cd: 24,
      blurb: "7 s: shots use the struck shield's weakest damage type at 90% damage. Impact damage is unchanged.",
    },
    mines: {
      name: 'Mine Belt',
      cd: 25,
      blurb:
        '5 mines: 140 explosive splash each, 30 s. Arm in 1.5 s. Visible at 80 m (Sapper: 160 m), or when revealed.',
    },
    emp: {
      name: 'EMP Pulse',
      cd: 30,
      blurb:
        'Ends enemy hull skills within 180 m, adds 5 s to their cooldowns, shuts turrets off and wipes mines, walls and beacons.',
    },
    ram: {
      name: 'Ram Charge',
      cd: 20,
      blurb:
        '1.5 s at 2.2x speed, 50% turning; you take no impact damage. First enemy hit takes 220 hull damage and knockback.',
    },
    recall: {
      name: 'Recall Beacon',
      cd: 24,
      blurb:
        'Drop a beacon, then press again within 10 s to snap back to it with the shield you had. Enemies can shoot the beacon.',
    },
    scan: {
      name: 'Deep Scan',
      cd: 28,
      blurb:
        'Reveals every enemy within 650 m to your team for 5 s, cloaked ones and decoys included. They take 12% more damage from your team.',
    },
    vent: {
      name: 'Vent',
      cd: 18,
      blurb:
        'Dumps your weapon heat as a 120 m explosive shockwave, up to 400 damage with both guns hot. Your guns cool at once.',
    },
  };
  const SHIPSKILL = {
    interceptor: 'dash',
    recon: 'cloak',
    fighter: 'overcharge',
    engineer: 'deploy',
    lancer: 'siege',
    frigate: 'bulwark',
    harpoon: 'tether',
    mirage: 'phantom',
    aegis: 'wall',
    prism: 'shift',
    sapper: 'mines',
    breaker: 'emp',
    breacher: 'ram',
    anchor: 'recall',
    oracle: 'scan',
    furnace: 'vent',
  };
  const FLARE_T = 3,
    REPAIR = 0.35,
    REPAIR_T = 4,
    DASH_T = 1,
    DASH_X = 2.6,
    OC_T = 6,
    OC_ROF = 1.3,
    BW_T = 6,
    BW_RES = 0.4,
    BW_SH = 0.3,
    BW_R = 150;
  const CK_T = 6,
    AMB_T = 1.5,
    AMB_X = 1.3,
    TUR_T = 20,
    TUR_HP = 500,
    TUR_R = 320,
    TUR_HR = 90,
    TUR_HEAL = 0.03,
    TUR_SIZE = 3,
    SG_T = 7,
    SG_SPD = 0.3,
    SG_TURN = 0.6,
    SG_DMG = 1.45,
    SG_PROJ = 1.35,
    SG_HEAT = 0.6;
  // the ten newer hull skills (see SKILLS)
  const TH_T = 4,
    TH_R = 300,
    TH_BREAK = 450,
    TH_CAP = 0.6,
    TH_PULL = 30,
    TH_SELF = 0.8,
    PH_T = 6,
    PH_OFF = 15,
    WL_T = 6,
    WL_HP = 1200,
    WL_W = 40,
    WL_H = 25,
    WL_D = 40,
    PS_T = 7,
    PS_DMG = 0.9,
    MN_N = 5,
    MN_ARM = 1.5,
    MN_TRIG = 25,
    MN_DMG = 140,
    MN_SPL = 30,
    MN_T = 30,
    MN_MAX = 10,
    MN_VIS = 80,
    EMP_R = 180,
    EMP_CD = 5,
    EMP_OFF = 5,
    RM_T = 1.5,
    RM_X = 2.2,
    RM_TURN = 0.5,
    RM_DMG = 220,
    RM_KNOCK = 40,
    RC_T = 10,
    RC_HP = 150,
    SC_T = 5,
    SC_R = 650,
    SC_X = 1.12,
    VT_R = 120,
    VT_DMG = 200,
    ACT_T = { tether: TH_T, phantom: PH_T, wall: WL_T, shift: PS_T, scan: SC_T };
  const skillKey = (s, i) => (i === 0 ? 'flare' : i === 1 ? 'repair' : SHIPSKILL[s.lo.hull]);
  function skillReset(s) {
    s.cd = [0, 0, 0];
    s.flareT = s.repT = s.dashT = s.ocT = s.bwT = s.ckT = s.sgT = s.ambT = 0;
    s.actT = s.thT = s.rmT = s.rcT = s.scT = 0;
    s.thBy = null;
    s.thById = 0;
    s.lk = s.lkTo = null;
    s.lkT = 0;
  }
  // activates slot i if ready; returns the skill's key (the server applies hull/shield effects, see Match.skillFx)
  function useSkill(s, i) {
    if (!s.alive || s.cd[i] > 0) return null;
    const k = skillKey(s, i);
    s.cd[i] = SKILLS[k].cd;
    if (k === 'flare') {
      s.flareT = FLARE_T;
      s.lk = s.lkTo = null;
      s.lkT = 0;
    } else if (k === 'repair') s.repT = REPAIR_T;
    else if (k === 'dash') {
      s.dashT = DASH_T;
      s.prot = 0;
    } else if (k === 'overcharge') s.ocT = OC_T;
    else if (k === 'bulwark') s.bwT = BW_T;
    else if (k === 'cloak') s.ckT = CK_T;
    else if (k === 'siege') s.sgT = SG_T;
    else if (k === 'recall') {
      if (s.rcT > 0) {
        if (s.thT > 0) {
          s.cd[i] = 0.3;
          return null;
        }
        s.rcT = 0;
        s.actT = 0;
      } else {
        s.rcT = RC_T;
        s.actT = RC_T;
        s.cd[i] = 0.6;
      }
    } else if (k === 'vent') {
      s.ventH = s.heat + s.heat2;
      s.heat = s.heat2 = 0;
      s.oh = s.oh2 = false;
    } else if (k === 'ram') {
      s.rmT = RM_T;
      s.actT = RM_T;
    } else if (ACT_T[k]) s.actT = ACT_T[k];
    return k;
  }
  function skillTick(s, dt) {
    for (let i = 0; i < 3; i++) if (s.cd[i] > 0) s.cd[i] = Math.max(0, s.cd[i] - dt);
    if (s.flareT > 0) s.flareT = Math.max(0, s.flareT - dt);
    if (s.repT > 0) s.repT = Math.max(0, s.repT - dt);
    if (s.dashT > 0) s.dashT = Math.max(0, s.dashT - dt);
    if (s.ocT > 0) s.ocT = Math.max(0, s.ocT - dt);
    if (s.bwT > 0) s.bwT = Math.max(0, s.bwT - dt);
    if (s.ckT > 0) s.ckT = Math.max(0, s.ckT - dt);
    if (s.sgT > 0) s.sgT = Math.max(0, s.sgT - dt);
    if (s.ambT > 0) s.ambT = Math.max(0, s.ambT - dt);
    if (s.actT > 0) s.actT = Math.max(0, s.actT - dt);
    if (s.thT > 0) s.thT = Math.max(0, s.thT - dt);
    if (s.rmT > 0) s.rmT = Math.max(0, s.rmT - dt);
    if (s.scT > 0) s.scT = Math.max(0, s.scT - dt);
    if (s.rcT > 0) {
      s.rcT -= dt;
      if (s.rcT <= 0) {
        s.rcT = 0;
        s.cd[2] = Math.max(s.cd[2], SKILLS.recall.cd);
      }
    }
  }
  const skillState = s => [
    s.cd[0],
    s.cd[1],
    s.cd[2],
    s.flareT,
    s.repT,
    s.dashT,
    s.ocT,
    s.bwT,
    s.ckT || 0,
    s.sgT || 0,
    s.ambT || 0,
    s.actT || 0,
    s.thT || 0,
    s.rmT || 0,
    s.rcT || 0,
    s.thBy ? s.thBy.id : 0,
  ];
  function setSkillState(s, a) {
    if (!Array.isArray(a) || a.length < 8) return;
    s.cd[0] = a[0];
    s.cd[1] = a[1];
    s.cd[2] = a[2];
    s.flareT = a[3];
    s.repT = a[4];
    s.dashT = a[5];
    s.ocT = a[6];
    s.bwT = a[7];
    if (a.length >= 11) {
      s.ckT = a[8];
      s.sgT = a[9];
      s.ambT = a[10];
    }
    if (a.length >= 16) {
      s.actT = a[11];
      s.thT = a[12];
      s.rmT = a[13];
      s.rcT = a[14];
      s.thById = a[15];
    }
  }
  // how long a skill's effect still runs (the HUD lights its box while it does); a turret's time comes from the server
  function skillAct(s, k) {
    if (ACT_T[k] || k === 'ram' || k === 'recall') return s.actT || 0;
    return k === 'flare'
      ? s.flareT
      : k === 'repair'
        ? s.repT
        : k === 'dash'
          ? s.dashT
          : k === 'overcharge'
            ? s.ocT
            : k === 'bulwark'
              ? s.bwT
              : k === 'cloak'
                ? s.ckT
                : k === 'siege'
                  ? s.sgT
                  : k === 'deploy'
                    ? s.turT || 0
                    : 0;
  }
  // bolt speed of a ship's gun right now (Siege Mode makes it faster): use it for leading targets
  const pspd = (s, slot) => {
      const w = wepOf(s.lo, slot);
      return w.beam ? BEAM_SPD : w.spd * (s.sgT > 0 ? SG_PROJ : 1);
    },
    srange = (s, slot) => wrange(s.lo, slot) * (s.sgT > 0 ? SG_PROJ : 1);
  // ---------- lock-on: keep your target near the nose and in range for LOCK_T to lock it. Locked rockets home in.
  const LOCK_T = 0.9,
    LOCK_CONE = Math.cos(0.35),
    HOME_TURN = 1.6,
    HOME_DELAY = 0.12;
  function lockRange(s) {
    return Math.max(srange(s, 0), srange(s, 1)) * (s.lo.hull === 'recon' ? 1.25 : s.lo.hull === 'harpoon' ? 1.32 : 1.1);
  }
  function targetable(s) {
    return !!s && s.alive && !s.engineOff && !(s.ckT > 0);
  }
  function lockStep(s, dt) {
    if (s.tgt && s.tgt.engineOff) s.tgt = null;
    const t = s.tgt;
    let ok = false;
    if (targetable(t) && s.alive && t.team !== s.team && !(t.flareT > 0)) {
      _d.subVectors(t.pos, s.pos);
      const dist = _d.length();
      fwdOf(s, _f);
      ok = dist < lockRange(s) && _f.dot(_d) > LOCK_CONE * dist;
    }
    if (!ok) {
      s.lkTo = null;
      s.lkT = 0;
      s.lk = null;
      return;
    }
    if (s.lkTo !== t) {
      s.lkTo = t;
      s.lkT = 0;
      s.lk = null;
    }
    s.lkT += (dt * (s.lo.hull === 'recon' ? 1.45 : 1) * (s.lockX || 1)) / (t.lo.hull === 'mirage' ? 1.3 : 1);
    if (s.lkT >= LOCK_T) s.lk = t;
  }
  // steers a homing bolt toward tp; returns false once the target is behind it (the bolt then flies straight)
  function homeStep(b, tp, dt) {
    _d.subVectors(tp, b.p);
    const L = _d.length();
    if (L < 1e-3) return true;
    _d.divideScalar(L);
    const spd = b.v.length();
    _v.copy(b.v).divideScalar(spd || 1);
    const c = clamp(_v.dot(_d), -1, 1);
    if (c < 0.1) return false;
    const ang = Math.acos(c);
    if (ang > 1e-4) {
      _v.lerp(_d, Math.min(1, (HOME_TURN * dt) / ang)).normalize();
    }
    b.v.copy(_v).multiplyScalar(spd);
    return true;
  }
  // ---------- Haven: a persistent sector. Its asteroids are voxel grids mined cube by cube; the station sits inside the ring.
  const AST_V = 1.5,
    AST_C = 3,
    ORES = ['ferrite', 'lumen', 'pyrene', 'qubite'],
    ORE_XP = [1.5, 6, 10, 18],
    ORE_LVL = [1, 10, 20, 35],
    MINE_RANGE = 170,
    MINE_T = 0.25,
    DOCK_R = 60,
    HUB_R = 18,
    SKILL_MAX = 60,
    GATE_R = 42,
    WRECK_R = 30;
  // salvage from pirate wrecks, and what fits in a cargo hold
  const SALV = ['scrap', 'circuitry', 'core', 'fluxCore', 'plasmaCell', 'voidHeart'],
    EXTRA_ORES = ['aetherium', 'solarium', 'voidstone'],
    SALV_XP = { scrap: 2, circuitry: 6, core: 25, fluxCore: 35, plasmaCell: 55, voidHeart: 110, hcore: 150 },
    RAW = ORES.concat(EXTRA_ORES, SALV);
  // legendary materials (v23), only for Tier V modules: Prismatic Qubite turns up now and then when a Mining 55+ pilot cuts Qubite
  // in Black Rim; a Hunter command core is sometimes in a dead hunter's wreck, and only a Salvage 55+ pilot can pull it out
  const LEGEND = ['prism', 'hcore'],
    PRISM_LVL = 55,
    PRISM_P = 1 / 400,
    HCORE_LVL = 55,
    HCORE_P = 0.08;
  // A full Fighter hold carried ~1.5 km each way earns about what the old per-item XP gave.
  const HAUL_K = 1.3; // XP per item-km, paid at unload
  // Species are also the inventory and market catalog: no separate purchasable seed list.
  const BIO_SEEDS = (() => {
    // Catalog IDs are save keys. The two starter sectors predate their current display names.
    const zones = {
      quarry: 'Haven',
      haven: 'Solara Belt',
      abyss: 'Velvet Abyss',
      drift: 'The Drift',
      foundry: 'The Foundry',
      reach: 'Shattered Reach',
      rim: 'Black Rim',
      crucible: 'The Crucible',
    };
    // Forms: six variants each of column, vine, rosette, tree, fan and cap.
    // Key, seed type, tier, level, hours, credits/plant, H2O, mineral, form, tint, sectors, local weight, field note.
    // prettier-ignore
    const rows = [
      ['glowkelp', 'Spores', 1, 1, 1, 125, 1, null, 6, '#48f7bc', ['quarry', 'haven'], 60,
        'A ripple of green runs from root to tip when a ship passes.'],
      ['tinwhistle', 'Nuts', 1, 1, 1.5, 160, 1, null, 18, '#ffc47c', ['quarry'], 25,
        'Hollow twigs whistle in the air vents of mining rigs.'],
      ['sunsail', 'Seeds', 1, 1, 2, 195, 1, null, 24, '#ffdf58', ['haven'], 35,
        'One broad pleated leaf tacks into the solar wind.'],
      ['dewglass_reed', 'Seeds', 1, 1, 3, 250, 1, null, 0, '#89eeff', ['haven', 'abyss'], 20,
        'Mist beads inside its clear stem like a string of pearls.'],
      ['pocket_mint', 'Pips', 1, 2, 4, 300, 2, null, 12, '#a6ef67', ['quarry', 'drift'], 10,
        'Miners tuck a cool, coin-shaped leaf inside each glove.'],
      ['breadcap', 'Spores', 1, 3, 5, 345, 2, null, 30, '#ffac64', ['haven', 'drift', 'foundry'], 15,
        'Smells like a warm galley, even on a ship abandoned for years.'],

      ['starpepper', 'Seeds', 2, 5, 6, 395, 1, null, 19, '#ff5946', ['haven', 'abyss'], 14,
        'Five hot lobes surround a single icy seed chamber.'],
      ['kitevine', 'Seeds', 2, 6, 7, 435, 1, null, 7, '#a7a3ff', ['abyss', 'drift'], 20,
        'Loose runners trail diamond leaves on a thread of silk.'],
      ['velvet_ear', 'Spores', 2, 8, 8, 475, 2, null, 31, '#ed79cd', ['abyss'], 18,
        'Soft inner folds tremble at the call of a passing shoal.'],
      ['bellows_fern', 'Spores', 2, 10, 9, 510, 2, null, 25, '#ff8148', ['foundry', 'crucible'], 18,
        'Fans out to vent a puff of copper dust at sundown.'],
      ['docklight', 'Bulbs', 2, 12, 10, 545, 2, null, 1, '#75ff86', ['drift', 'reach'], 14,
        'Grows in pairs along old berth rails, still blinking in sync.'],
      ['boltwort', 'Seeds', 2, 14, 12, 610, 2, null, 13, '#96c7ec', ['foundry', 'reach', 'rim', 'crucible'], 10,
        'Its first leaves fit neatly into the sockets of missing bolts.'],

      ['cryomoss', 'Spores', 3, 15, 14, 675, 2, 'lumen', 32, '#9cf8ff', ['drift'], 10,
        'Frost follows its velvet cushions across cold engine blocks.'],
      ['geode_rose', 'Seeds', 3, 16, 16, 730, 2, 'lumen', 14, '#ff97b8', ['quarry'], 5,
        'A rocky bud splits down six seams to reveal a crystal heart.'],
      ['lullaby_cane', 'Seeds', 3, 18, 18, 785, 2, 'aetherium', 2, '#ab82f7', ['abyss'], 9,
        'Anglers tap the stem to hear the last song it caught in the mist.'],
      ['copperwake', 'Spores', 3, 20, 20, 840, 2, 'pyrene', 26, '#e68c5e', ['foundry', 'drift'], 8,
        'Each frond keeps the curl of the exhaust plume it grew in.'],
      ['signal_palm', 'Nuts', 3, 22, 22, 890, 3, 'pyrene', 20, '#ffe088', ['reach', 'rim'], 8,
        'Magnetic fruit all point toward the nearest iron hull.'],
      ['sunspool', 'Pods', 3, 24, 24, 940, 3, 'pyrene', 8, '#ffba35', ['haven', 'foundry'], 6,
        'Stores daylight in coils that unwind in the dark.'],

      ['solbloom', 'Bulbs', 4, 25, 28, 1075, 2, 'solarium', 15, '#ffda38', ['foundry'], 7,
        'Petals focus sunlight into a white spark above the flower.'],
      ['blackbox_fig', 'Pips', 4, 26, 30, 1120, 3, 'pyrene', 21, '#ce7854', ['drift', 'reach'], 6,
        'Cut one open and the rings trace every impact the hull took.'],
      ['rivetcap', 'Spores', 4, 28, 32, 1165, 2, 'pyrene', 33, '#ee604a', ['foundry', 'crucible'], 6,
        'A molten red button cools into a perfect metal dome.'],
      ['lantern_lace', 'Pods', 4, 30, 36, 1250, 3, 'aetherium', 9, '#ff8ef1', ['abyss'], 5,
        'Tiny lamps in the knots lure hatchlings into its shelter.'],
      ['comet_rush', 'Seeds', 4, 32, 40, 1330, 3, 'lumen', 3, '#63dbfc', ['drift', 'reach'], 5,
        'A plume of pale seeds streams from the tip in zero gravity.'],
      ['wakeveil', 'Spores', 4, 34, 44, 1410, 3, 'pyrene', 27, '#f86f92', ['rim'], 5,
        'Paper-thin fins turn scarlet in the wake of the Black Crown.'],

      ['keelbone', 'Seeds', 5, 35, 48, 1525, 3, 'solarium', 4, '#d6ffe8', ['reach'], 3,
        'Pale ribs grow one deck apart inside a sleeping capital ship.'],
      ['furnace_morel', 'Spores', 5, 36, 54, 1685, 3, 'pyrene', 34, '#ff7032', ['foundry'], 3,
        'Honeycomb pits cradle embers long after the forge goes cold.'],
      ['nebula_orchid', 'Pod', 5, 38, 60, 1790, 3, 'solarium', 10, '#cf8cff', ['reach'], 3,
        'A miniature emerald cloud swirls in each violet throat.'],
      ['siren_wheel', 'Bulbs', 5, 39, 66, 1895, 3, 'aetherium', 16, '#f657ba', ['abyss'], 3,
        'Spins a slow pink spiral that shoals follow for kilometers.'],
      ['pulsewood', 'Nuts', 5, 40, 72, 1990, 4, 'qubite', 22, '#ff546c', ['rim'], 3,
        'Sap beats in time with the nearest running reactor.'],
      ['lost_choir', 'Spores', 5, 41, 84, 2230, 4, 'aetherium', 28, '#80f0da', ['drift'], 3,
        'Each blade hums a different note of an old departure chime.'],

      ['afterimage', 'Spores', 6, 42, 90, 2380, 3, 'solarium', 29, '#50ffc5', ['reach'], 2,
        'Its green reflection keeps swaying after the fronds go still.'],
      ['cinder_crown', 'Nuts', 6, 44, 96, 2465, 4, 'pyrene', 23, '#ff9450', ['foundry', 'crucible'], 2,
        'A ring of bright coals takes the place of fallen leaves.'],
      ['redshift_briar', 'Pips', 6, 46, 108, 2700, 4, 'qubite', 11, '#ff395d', ['rim'], 2,
        'Berries ripen from blue to red as they spiral away from the root.'],
      ['stillpoint', 'Bulbs', 6, 47, 120, 2865, 4, 'aetherium', 17, '#b8b2ff', ['drift'], 1,
        'A bead of water hangs perfectly still above the open petals.'],
      ['last_beacon', 'Bulbs', 6, 48, 144, 3235, 4, 'lumen', 5, '#fff5a6', ['rim', 'reach'], 1,
        'Flashes the call sign of the ship where it first took root.'],
      ['voidspore', 'Nucleus', 6, 50, 168, 3590, 4, 'voidstone', 35, '#995bff', ['rim'], 1,
        'Seven rings of violet dust orbit a cap that casts no shadow.'],
    ];
    const seeds = {};
    for (const [key, type, tier, reqLv, hours, price, water, ore, form, color, sectors, weight, trait] of rows) {
      const id = `seed_${key}`;
      const cropName = key
        .split('_')
        .map(word => word[0].toUpperCase() + word.slice(1))
        .join(' ');
      const care = { gas_h2o: water };
      if (tier >= 2) care.gas_nitrogen = tier >= 5 ? 2 : 1;
      if (ore) care[ore] = tier >= 5 ? 2 : 1;
      seeds[id] = {
        id,
        name: `${cropName} ${type}`,
        crop: `crop_${key}`,
        cropName,
        tier,
        reqLv,
        growSec: hours * 3600,
        yieldMin: 2,
        yieldMax: tier >= 3 ? 4 : 3,
        xp: hours * (40 + tier * 8),
        price,
        zone: sectors.map(s => zones[s]).join(' / '),
        trait,
        form,
        color,
        care,
        sectors,
        weight,
      };
    }
    return seeds;
  })();
  // rough credit value of everything, used for bot bounties and future trading
  const VALUE = {
    ferrite: 1,
    lumen: 4,
    pyrene: 7,
    qubite: 16,
    aetherium: 28,
    solarium: 48,
    voidstone: 85,
    scrap: 2,
    circuitry: 8,
    core: 40,
    fluxCore: 65,
    plasmaCell: 120,
    voidHeart: 260,
    plate: 6,
    lens: 22,
    charge: 38,
    aetherIngot: 150,
    solarBar: 260,
    voidPrism: 450,
    mlaser2: 180,
    cargo1: 160,
    armor1: 220,
    wtune1: 200,
    sboost1: 240,
    lattice: 200,
    prism: 1000,
    hcore: 1500,
    plaser1: 450,
    plaser2: 850,
    plaser3: 1950,
    plaser4: 4500,
    plaser5: 17350,
    acan1: 800,
    acan2: 1550,
    acan3: 3400,
    acan4: 6750,
    acan5: 22400,
    rpod1: 800,
    rpod2: 1550,
    rpod3: 3400,
    rpod4: 6750,
    rpod5: 21800,
    mdrv1: 1500,
    mdrv2: 2950,
    mdrv3: 6300,
    mdrv4: 12350,
    mdrv5: 34750,
    sflak1: 850,
    sflak2: 1650,
    sflak3: 3600,
    sflak4: 7100,
    sflak5: 23200,
    pmort1: 950,
    pmort2: 1850,
    pmort3: 4000,
    pmort4: 7900,
    pmort5: 25400,
    aemit1: 900,
    aemit2: 1750,
    aemit3: 3800,
    aemit4: 7500,
    aemit5: 24200,
    rgat1: 850,
    rgat2: 1650,
    rgat3: 3550,
    rgat4: 7000,
    rgat5: 22900,
    mbeam1: 600,
    mbeam2: 1200,
    mbeam3: 2700,
    mbeam4: 5800,
    mbeam5: 19500,

    mlaser3: 400,
    mlaser4: 1000,
    mlaser5: 2250,
    mlaser6: 10000,
    cargo2: 350,
    cargo3: 700,
    cargo4: 1750,
    cargo5: 8450,
    armor2: 450,
    armor3: 900,
    armor4: 2050,
    armor5: 8950,
    wtune2: 400,
    wtune3: 800,
    wtune4: 1900,
    wtune5: 10100,
    sboost2: 500,
    sboost3: 1050,
    sboost4: 2650,
    sboost5: 11350,
    // v32.0 Bio-Industry: Seeds, Crops, Compost, Nebula Gases, Cooked Rations & Tactical Consumables
    bio_compost: 18,
    gas_h2o: 18,
    gas_nitrogen: 22,
    liquidNitrogen: 66,
    gas_ion: 22,
    gas_velvet: 58,
    gas_amber: 135,
    gas_slag: 280,
    gas_aether: 540,
    gas_void: 980,
    food_solara_skewer: 95,
    food_miners_feast: 110,
    food_pepper_seared: 240,
    food_cryo_broth: 480,
    food_solar_elixir: 860,
    food_orchid_tea: 1550,
    food_void_banquet: 2950,
    cons_hull_patch: 75,
    cons_shield_cell: 95,
    cons_thermal_purge: 195,
    cons_overdrive_cell: 360,
  };
  const NAMES2 = {
    ferrite: 'Ferrite',
    lumen: 'Lumen',
    pyrene: 'Pyrene',
    qubite: 'Qubite',
    aetherium: 'Aetherium',
    solarium: 'Solarium',
    voidstone: 'Voidstone',
    scrap: 'Scrap',
    circuitry: 'Circuitry',
    core: 'Pirate core',
    fluxCore: 'Flux Coil',
    plasmaCell: 'Solar Capacitor',
    voidHeart: 'Void Singularity Core',
    plate: 'Ferrite plate',
    lens: 'Focusing lens',
    charge: 'Shaped charge',
    aetherIngot: 'Aetherium Alloy',
    solarBar: 'Solarium Matrix',
    voidPrism: 'Voidstone Core',
    lattice: 'Qubite lattice',
    prism: 'Prismatic Qubite',
    hcore: 'Hunter command core',
    // v32.0 Bio-Industry display names
    bio_compost: 'Fish Bio-Compost',
    gas_h2o: 'H2O',
    gas_nitrogen: 'Nitrogen',
    liquidNitrogen: 'Liquid Nitrogen',
    gas_ion: 'Ion Vapor',
    gas_velvet: 'Velvet Mist',
    gas_amber: 'Amber Plasma',
    gas_slag: 'Solar Gas',
    gas_aether: 'Aether Fume',
    gas_void: 'Void Condensate',
    food_solara_skewer: 'Solara Fish Skewer',
    food_miners_feast: "Prospector's Chowder",
    food_pepper_seared: 'Starpepper Seared Fillet',
    food_cryo_broth: 'Cryomoss Bastion Broth',
    food_solar_elixir: 'Solbloom Velocity Elixir',
    food_orchid_tea: 'Nebula Orchid Infusion',
    food_void_banquet: 'Apex Void Banquet',
    cons_hull_patch: 'Nanite Hull Patch',
    cons_shield_cell: 'Capacitor Shield Cell',
    cons_thermal_purge: 'Thermal Purge Cell',
    cons_overdrive_cell: 'Overdrive Surge Cell',
  };
  // flavour text (v22): f = tooltip line under the stats, x = longer "examine" line
  const FLAVOR = {
    gas_h2o: {
      f: 'A clear sample from the clouds of Haven and Solara Belt.',
      x: 'Refill the greenhouse reservoir or make stock and infusions at the Hub Galley.',
    },
    gas_nitrogen: {
      f: 'A cooling gas for the Shield Booster II.',
      x: 'Skim in Haven or Solara Belt. Feed pods, make purge cells or refine three into one Liquid Nitrogen.',
    },
    liquidNitrogen: {
      f: 'Cryogenic coolant, sealed for transport.',
      x: 'Refine three Nitrogen at the Hub. Cool Cargo Pods II–V and Fuel Scoop Mk IV.',
    },
    'ferrite': {
      'f': 'Plain metal. Most useful things start that way.',
      'x': 'A rough chunk with more honest weight than shine. The Hub station can turn it into Ferrite plate.',
    },
    'lumen': {
      'f': 'A little light caught in a lot of rock.',
      'x': 'Pale seams interrupt the dull stone. Refine it for a Focusing lens when admiring it stops paying.',
    },
    'pyrene': {
      'f': 'A warm-looking seam in a cold place.',
      'x': 'Its color does most of the boasting. The useful part comes later, in a Shaped charge.',
    },
    'qubite': {
      'f': 'Violet stone. Everyone wants it; few go and get it.',
      'x': 'Only Black Rim yields it. The station turns it into Qubite lattice for the better modules, and every so often a seam gives up something stranger.',
    },
    'scrap': {
      'f': "Someone else's ship, sorted by hand.",
      'x': 'Bent edges, old welds and a few straight pieces worth saving. Enough for another job.',
    },
    'circuitry': {
      'f': 'The hull gave up before the wiring did.',
      'x': 'A tangle of surviving boards and connectors. Keep the clean ends out of the scrap pile.',
    },
    'core': {
      'f': 'The most valuable part of a very poor encounter.',
      'x': 'A Pirate core salvaged from a wreck. The casing tells you more about its owners than you wanted to know.',
    },
    'plate': {
      'f': 'Straight edges are a station luxury.',
      'x': 'Ferrite plate, stacked cleanly for once. A modest beginning for something that has to survive outside.',
    },
    'lens': {
      'f': 'A clear view, carefully manufactured.',
      'x': 'A Focusing lens refined from Lumen. The surface is clean enough to make the rest of the bench look bad.',
    },
    'charge': {
      'f': 'All the untidy work packed into a tidy shape.',
      'x': 'A Shaped charge refined from Pyrene. The casing leaves very little room for decoration.',
    },
    'mlaser2': {
      'f': 'For pilots who prefer their rocks in smaller pieces.',
      'x': 'A Mining Laser Mk II with the finish already scuffed. It belongs at an asteroid, not on a shelf.',
    },
    'cargo1': {
      'f': 'More room for the things you meant to leave behind.',
      'x': 'A Cargo Pod I built with sensible corners. The packing arguments are your responsibility.',
    },
    'armor1': {
      'f': 'Another layer between the work and the worker.',
      'x': 'Armor Plating I with a plain, practical finish. It looks better after the first scratch.',
    },
    'wtune1': {
      'f': 'A small box with a very particular job.',
      'x': 'A Weapon Tuning Kit I assembled from useful parts, with no space wasted on presentation.',
    },
    'lattice': {
      'f': 'Qubite, persuaded into a shape.',
      'x': 'A Qubite lattice grown on a bench at the Hub. Tier IV and V modules are built around one.',
    },
    'prism': {
      'f': 'It splits the light and keeps the best part.',
      'x': 'Prismatic Qubite, cut from deep in a Black Rim seam. Pilots who find one tend to go quiet about where.',
    },
    'hcore': {
      'f': 'The hunter is gone. Its orders are still running.',
      'x': 'A Hunter command core, pulled intact from a hunter wreck. Only a careful salvager gets one out without frying it.',
    },
    'plaser1': {
      'f': 'Light that arrives on time.',
      'x': 'A bench-built Pulse Laser. The lens stack is the expensive part; the rest is careful wiring.',
    },
    'acan1': {
      'f': 'Loud, close and honest about it.',
      'x': 'A crafted Autocannon with a feed that someone hand-fitted. It wants the target near and the trigger held.',
    },
    'rpod1': {
      'f': 'Every tube has an opinion about the target.',
      'x': 'Crafted Rocket Pods packed with Shaped charges. Lock on first and they do the arguing.',
    },
    'mdrv1': {
      'f': 'Patience, launched at speed.',
      'x': 'A crafted Mag Driver. The rails hum for a moment before each slug, and then everything is quiet again.',
    },
    'sflak1': {
      'f': 'Six reasons to stay back.',
      'x': 'A bench-built Scatter Flak cannon with a wide choke. Up close, nothing in front of the muzzle gets to negotiate.',
    },
    'pmort1': {
      'f': 'Slow, bright, and impossible to ignore.',
      'x': 'A crafted Plasma Mortar built around a reinforced containment ring. Its superheated orbs leave shields smoking.',
    },
    'aemit1': {
      'f': 'One hit is rarely the end of it.',
      'x': 'A crafted Arc Emitter tuned to leap across nearby hulls. Wingmates flying in tight formation learn to spread out fast.',
    },
    'rgat1': {
      'f': 'Six barrels, one continuous argument.',
      'x': 'A crafted Rotary Gatling with hand-balanced feed drums. Hold the trigger down and watch the heat gauge climb.',
    },
    'mbeam1': {
      'f': 'A steady hand in a bad fight.',
      'x': 'A bench-built Nanite Repair Beam. Aim at a wingmate to patch shields and hull, or sweep hostiles to disrupt them.',
    },
    'sboost1': {
      'f': 'The reassuring part is the casing staying closed.',
      'x': 'A Shield Booster I with its connectors tucked neatly away. Someone took care over the last few screws.',
    },
    'mlaser3': {
      'f': 'A cleaner cut starts with a cleaner bench.',
      'x': 'The familiar housing now sits square around its lens. Someone finally removed the shims that were doing most of the convincing.',
    },
    'mlaser4': {
      'f': 'The violet seam was not in the old workshop drawings.',
      'x': 'Qubite sits beside a recovered Pirate core behind the lens mount. The finish is practical; the faint color inside is harder to account for.',
    },
    'mlaser5': {
      'f': 'The expensive part is how little it moves.',
      'x': 'A Qubite lattice holds the assembly in a precise frame. Even the service cover feels as though it was measured twice.',
    },
    'mlaser6': {
      'f': 'A fine tool to bring home. A fine tool to leave in a wreck.',
      'x': 'Prismatic Qubite catches the light around a Hunter command core. The Hub bench feels too ordinary for it; Black Rim would be glad to take it back.',
    },
    'cargo2': {
      'f': 'The corners finally agree with the lid.',
      'x': 'The rails sit straight and the latch closes without persuasion. A familiar box, built by someone who had to use the last one.',
    },
    'cargo3': {
      'f': 'The packing list does not explain the violet braces.',
      'x': 'Qubite runs through the frame around a salvaged Pirate core. The scuffed exterior is reassuringly ordinary. The inner fittings are not.',
    },
    'cargo4': {
      'f': 'Good packing deserves a carefully built box.',
      'x': 'A Qubite lattice gives the frame an orderly, exact finish. The joints are neat enough to make a dent feel personal.',
    },
    'cargo5': {
      'f': 'A valuable hold starts with the hold itself.',
      'x': "Prismatic Qubite and a Hunter command core sit behind an unassuming shell. In Black Rim, the box can become part of someone else's load.",
    },
    'armor2': {
      'f': 'The next layer fits without an argument.',
      'x': 'The brackets line up and the edges sit flush. Someone spent the extra time where the pilot would never see it.',
    },
    'armor3': {
      'f': 'There is violet showing beneath the scuffs.',
      'x': 'Qubite threads through the layered assembly beside a recovered Pirate core. The outer plate still looks like honest work; the inside invites questions.',
    },
    'armor4': {
      'f': 'Every seam has been given proper attention.',
      'x': 'A Qubite lattice sits deep inside the layered panel. The mounting faces are clean, precise and unpleasant to imagine replacing.',
    },
    'armor5': {
      'f': 'Worth protecting, even when it is doing the protecting.',
      'x': 'The panel encloses Prismatic Qubite and a Hunter command core. Its careful finish is no claim of ownership once a Black Rim wreck changes hands.',
    },
    'wtune2': {
      'f': 'Same particular job. Much tidier wiring.',
      'x': 'The connectors are straight and the adjustment block sits firmly in its mount. There is room for a tool to reach every screw now.',
    },
    'wtune3': {
      'f': 'The wiring takes a violet turn.',
      'x': 'Qubite and a recovered Pirate core share the cramped housing. The ordinary casing looks like it would rather not discuss the arrangement.',
    },
    'wtune4': {
      'f': 'Precision leaves very little to look at.',
      'x': 'A Qubite lattice holds the internals in an exact pattern. The unmarked adjustment surfaces make careless hands feel unwelcome.',
    },
    'wtune5': {
      'f': 'A small box that makes a wreck worth searching.',
      'x': 'Prismatic Qubite surrounds a Hunter command core beneath the plain cover. At the Hub it draws quiet questions. In Black Rim it may draw a new owner.',
    },
    'sboost2': {
      'f': 'The last screws were worth doing properly.',
      'x': 'Connectors sit in straight rows beneath a clean cover. It is the same practical device, with fewer signs that the bench was in a hurry.',
    },
    'sboost3': {
      'f': 'The violet line disappears under the cover.',
      'x': 'A recovered Pirate core sits behind Qubite fittings. The housing closes neatly over an arrangement that still looks a little improvised.',
    },
    'sboost4': {
      'f': 'The cover closes with a very expensive click.',
      'x': 'A Qubite lattice frames the assembly with exact spacing. Everything fits without force, including the cost of replacing it.',
    },
    'sboost5': {
      'f': 'Reassuring on the ship. Tempting in the wreck.',
      'x': 'A Hunter command core sits within Prismatic Qubite fittings. The casing closes firmly, but Black Rim makes no promises about who opens it next.',
    },
  };
  // sector arrival banners and map/codex text
  const SECTOR_TEXT = {
    'gravlab': {
      'arrival':
        'Gravity Test Range. Dodge training drones and fly through the Meridian’s glowing hangar. No loot or XP.',
      'about':
        'Practice against drones or coast through the derelict Meridian. Mine a moonlet to shift its pull. Aim past the planetoid, cut engines to curve, then restart and thrust away. No PvP, loot or XP. Return through the Hub gate.',
    },
    'haven': {
      'arrival': 'Solara Belt. Easy patrols, warm light.',
      'about':
        'Lv 1–10 starter frontier with light patrols, starter ore, and gentle combat. Fill your hold or practice your weapons, then gate back to the Hub.',
    },
    'quarry': {
      'arrival': 'Haven. Rich T1–T3 veins, zero hostiles.',
      'about':
        'Peaceful mining sanctuary reached through the Hub Grand Gate. No enemies — just dense Ferrite, Lumen, Pyrene and Qubite asteroids.',
    },
    'abyss': {
      'arrival': 'Velvet Abyss. Lush clouds, soft signals.',
      'about':
        'Deep magenta-indigo gas clouds shelter exotic space creatures and gentle patrols. A sanctuary for anglers and explorers pushing past Haven.',
    },
    'drift': {
      'arrival': 'The Drift. Keep a little room to turn.',
      'about':
        'Old capital ships shelter more than dust. Pirates work the gaps between the rocks, but pilots cannot shoot each other here. A full hold makes the trip home feel longer.',
    },
    'foundry': {
      'arrival': 'The Foundry. Dense ore, hotter guns.',
      'about':
        'Smoldering copper dust and crowded Pyrite and Qubite veins. Heavy pirate wings guard the richest clusters, though your cargo is still kept on death.',
    },
    'reach': {
      'arrival': 'Shattered Reach. Mind the hulks.',
      'about':
        'A cold emerald graveyard of derelict capital ships and elite patrols. High-grade salvage hides behind breached bulkheads.',
    },
    'rim': {
      'arrival': 'Black Rim (Lv 50–60). Endgame PvE frontier — stay sharp.',
      'about':
        'Red light settles on crowded Qubite seams guarded by elite Hunter wings and the Black Crown dreadnought. Open-world PvE endgame (Lv 50–60): pilots cannot shoot each other here, and your cargo and fitted modules are safe.',
    },
    'hub': {
      'arrival': 'The Hub. Unload, refit, pick a gate.',
      'about':
        'Every trip starts and ends at the station here. Unload into your vault, refine, craft and fit modules, then choose a gate to Haven, Solara Belt, Velvet Abyss, The Drift, The Foundry, Shattered Reach, Black Rim or the Gravity Test Range. No combat here.',
    },
    'crucible': {
      'arrival': 'The Crucible. Team Warfront active — capture Keeps, Depots, and the Central Spire.',
      'about':
        'Persistent 2-team PvPvE Warfront where Solaris Vanguard and Obsidian Syndicate clash over Keeps, Supply Depots, and the Central Spire. Bring your PvE gear; no cargo is lost on death.',
    },
    'strike': {
      'arrival':
        'Strike Arena. Instanced Strike & Raid Boss encounter active — coordinate with your squad and engage the boss.',
      'about':
        'PvE-safe instanced boss arena for 3–5 player Strikes and the 8–10 player Flagship Raid. Bring your PvE gear; no cargo is lost on death.',
    },
  };
  // pirate and hunter radio lines, by moment: spot (new target), hurt, low (under 30% hull), kill, leave (hunter jumping out)
  const BARKS = {
    'pirates': {
      'spot': [
        'There. That hold looks worth the trouble.',
        'We need this one. Stay on it.',
        'Leave something for the rest of us.',
        'That one might cover the repairs.',
        'Leave the hull tidy if you can.',
        'Looks loaded. Try not to scatter it.',
        'Keep a little of that haul for us.',
        'Finally, something worth the fuel.',
        'Stay close. I paid for these patches.',
        'There is our next spare part.',
        'Take a look at that ship. Proper fittings.',
        'We split this one after the welding bill.',
        'Come on, we have a hold to fill.',
      ],
      'hurt': [
        'You scratched the patch!',
        'That is enough shooting at my ship.',
        'Keep them off the good plating!',
        'Still flying. Mostly.',
        'That plate was almost straight!',
        'Who left that seam exposed?',
        'I just paid to close that hole.',
        'Mind the bits I still need!',
        'Something expensive just came loose.',
        'The repair list is getting longer.',
        'That is not where the spare goes.',
        'Keep it together. The ship too.',
        'I can hear another bracket rattling.',
        'We are charging extra for that.',
        'Stop letting them test the welds!',
        'There goes the clean side.',
      ],
      'low': [
        'Pull back. Repairs cost more than this.',
        'No haul is worth another hull.',
        'Too many holes for this haul.',
        'Get us clear before the brackets go.',
        'The repair bill has won.',
        'We are leaving parts behind now.',
        'Save the ship. Argue about shares later.',
        'Nothing out here pays for this much welding.',
        'I need a dock, not another pass.',
        'Pull out while the engines still agree.',
      ],
      'kill': [
        'One down. Find the useful bits.',
        'Well, there is the repair money.',
        'Check the wreck before we start celebrating.',
        'Keep the useful pieces together.',
        'That load has had a change of plans.',
        'Someone count what is left.',
        'Not much ship left to negotiate with.',
        'Our turn to sort the cargo.',
        'We can settle the shares at the dock.',
      ],
    },
    'hunters': {
      'spot': [
        'Contact.',
        'Closing.',
        'Hold course.',
        'Keep pressure.',
        'Target acquired.',
        'Approaching target.',
        'Pursuit started.',
        'Tracking now.',
        'Closing the gap.',
        'Target ahead.',
        'Intercepting.',
        'Engaging target.',
        'Target selected.',
        'Range confirmed.',
      ],
      'hurt': [
        'Damage noted.',
        'Break away.',
        'Hit received.',
        'Hull struck.',
        'Adjusting approach.',
        'Damage confirmed.',
        'Maintaining pursuit.',
        'Impact recorded.',
        'Correcting course.',
        'Still operational.',
      ],
      'kill': [
        'Target down.',
        'Collect the cargo.',
        'Target destroyed.',
        'Engagement complete.',
        'Wreck located.',
        'Resistance ended.',
        'Begin recovery.',
        'Proceed to collection.',
        'Target neutralized.',
        'Clear to recover.',
      ],
      'leave': [
        'Load secured.',
        'Leaving.',
        'Cargo aboard. Departing.',
        'Hold full. Outbound.',
        'Recovery complete. Exiting.',
        'Haul aboard. Jumping out.',
        'Departing with cargo.',
        'Manifest complete. Leaving.',
      ],
    },
  };
  const REFINE = {
    plate: { from: 'ferrite', n: 5, xp: 3 },
    lens: { from: 'lumen', n: 5, xp: 9 },
    charge: { from: 'pyrene', n: 5, xp: 15 },
    aetherIngot: { from: 'aetherium', n: 5, xp: 28 },
    solarBar: { from: 'solarium', n: 5, xp: 45 },
    voidPrism: { from: 'voidstone', n: 5, xp: 75 },
    liquidNitrogen: { from: 'gas_nitrogen', n: 3, xp: 3 },
  };
  // sector modules (they never affect ranked). v23: five tiers per family (fam, tier); fx is what the fitted module changes
  // (mine: seconds per cube; cargo/hp/dmg/sh: multipliers). One module per slot, so tiers never stack. part: a crafted component, never fitted.
  const CRAFT = {
    mlaser2: {
      fam: 'mlaser',
      tier: 1,
      fx: { mine: 0.18 },
      name: 'Mining Laser Mk II',
      slot: 'tool',
      eng: 5,
      cost: { plate: 12, lens: 4 },
      xp: 40,
      blurb: 'Cuts a cube every 0.18 s instead of 0.25 s. Sectors only.',
    },
    cargo1: {
      fam: 'cargo',
      tier: 1,
      fx: { cargo: 1.3 },
      name: 'Cargo Pod I',
      slot: 'util',
      eng: 5,
      cost: { plate: 15, scrap: 10 },
      xp: 40,
      blurb: '+30% cargo hold in sectors.',
    },
    armor1: {
      fam: 'armor',
      tier: 1,
      fx: { hp: 1.15 },
      name: 'Armor Plating I',
      slot: 'util',
      eng: 10,
      cost: { plate: 20, scrap: 6 },
      xp: 60,
      blurb: '+15% hull in sectors.',
    },
    wtune1: {
      fam: 'wtune',
      tier: 1,
      fx: { dmg: 1.08 },
      name: 'Weapon Tuning Kit I',
      slot: 'mod',
      eng: 5,
      cost: { plate: 8, circuitry: 4 },
      xp: 50,
      blurb: '+8% weapon damage in sectors.',
    },
    sboost1: {
      fam: 'sboost',
      tier: 1,
      fx: { sh: 1.12 },
      name: 'Shield Booster I',
      slot: 'mod',
      eng: 10,
      cost: { lens: 6, circuitry: 4 },
      xp: 60,
      blurb: '+12% shield capacity in sectors.',
    },
    mlaser3: {
      name: 'Mining Laser Mk III',
      slot: 'tool',
      fam: 'mlaser',
      tier: 2,
      eng: 15,
      cost: { plate: 18, lens: 6, charge: 2 },
      xp: 100,
      fx: { mine: 0.16 },
      blurb: 'Cuts a cube every 0.16 s instead of 0.25 s. Sectors only.',
    },
    mlaser4: {
      name: 'Mining Laser Mk IV',
      slot: 'tool',
      fam: 'mlaser',
      tier: 3,
      eng: 30,
      cost: { plate: 48, lens: 16, core: 1, qubite: 6 },
      xp: 250,
      fx: { mine: 0.14 },
      blurb: 'Cuts a cube every 0.14 s instead of 0.25 s. Sectors only.',
    },
    mlaser5: {
      name: 'Mining Laser Mk V',
      slot: 'tool',
      fam: 'mlaser',
      tier: 4,
      eng: 45,
      cost: { plate: 84, lens: 28, core: 2, qubite: 12, lattice: 2 },
      xp: 600,
      fx: { mine: 0.12 },
      blurb: 'Cuts a cube every 0.12 s instead of 0.25 s. Sectors only.',
    },
    mlaser6: {
      name: 'Mining Laser Mk VI',
      slot: 'tool',
      fam: 'mlaser',
      tier: 5,
      eng: 60,
      cost: { plate: 144, lens: 48, core: 4, qubite: 24, lattice: 5, prism: 3, hcore: 1 },
      xp: 1500,
      fx: { mine: 0.1 },
      blurb: 'Cuts a cube every 0.1 s instead of 0.25 s. Sectors only.',
    },
    cargo2: {
      name: 'Cargo Pod II',
      slot: 'util',
      fam: 'cargo',
      tier: 2,
      eng: 15,
      cost: { plate: 26, scrap: 16, liquidNitrogen: 1 },
      xp: 100,
      fx: { cargo: 1.4 },
      blurb: '+40% cargo hold in sectors.',
    },
    cargo3: {
      name: 'Cargo Pod III',
      slot: 'util',
      fam: 'cargo',
      tier: 3,
      eng: 30,
      cost: { plate: 20, scrap: 28, core: 1, qubite: 4, liquidNitrogen: 1 },
      xp: 250,
      fx: { cargo: 1.5 },
      blurb: '+50% cargo hold in sectors.',
    },
    cargo4: {
      name: 'Cargo Pod IV',
      slot: 'util',
      fam: 'cargo',
      tier: 4,
      eng: 45,
      cost: { plate: 30, scrap: 42, core: 2, qubite: 8, lattice: 2, liquidNitrogen: 2 },
      xp: 600,
      fx: { cargo: 1.65 },
      blurb: '+65% cargo hold in sectors.',
    },
    cargo5: {
      name: 'Cargo Pod V',
      slot: 'util',
      fam: 'cargo',
      tier: 5,
      eng: 60,
      cost: { plate: 40, scrap: 64, core: 4, qubite: 16, lattice: 5, prism: 1, hcore: 2, liquidNitrogen: 3 },
      xp: 1500,
      fx: { cargo: 1.8 },
      blurb: '+80% cargo hold in sectors.',
    },
    armor2: {
      name: 'Armor Plating II',
      slot: 'util',
      fam: 'armor',
      tier: 2,
      eng: 15,
      cost: { plate: 40, scrap: 12 },
      xp: 100,
      fx: { hp: 1.2 },
      blurb: '+20% hull in sectors.',
    },
    armor3: {
      name: 'Armor Plating III',
      slot: 'util',
      fam: 'armor',
      tier: 3,
      eng: 30,
      cost: { plate: 80, scrap: 24, core: 2, qubite: 4 },
      xp: 250,
      fx: { hp: 1.25 },
      blurb: '+25% hull in sectors.',
    },
    armor4: {
      name: 'Armor Plating IV',
      slot: 'util',
      fam: 'armor',
      tier: 4,
      eng: 45,
      cost: { plate: 140, scrap: 42, core: 4, qubite: 8, lattice: 2 },
      xp: 600,
      fx: { hp: 1.3 },
      blurb: '+30% hull in sectors.',
    },
    armor5: {
      name: 'Armor Plating V',
      slot: 'util',
      fam: 'armor',
      tier: 5,
      eng: 60,
      cost: { plate: 240, scrap: 72, core: 8, qubite: 16, lattice: 5, prism: 1, hcore: 2 },
      xp: 1500,
      fx: { hp: 1.35 },
      blurb: '+35% hull in sectors.',
    },
    wtune2: {
      name: 'Weapon Tuning Kit II',
      slot: 'mod',
      fam: 'wtune',
      tier: 2,
      eng: 15,
      cost: { plate: 16, circuitry: 8 },
      xp: 100,
      fx: { dmg: 1.1 },
      blurb: '+10% weapon damage in sectors.',
    },
    wtune3: {
      name: 'Weapon Tuning Kit III',
      slot: 'mod',
      fam: 'wtune',
      tier: 3,
      eng: 30,
      cost: { plate: 32, circuitry: 16, core: 2, qubite: 6 },
      xp: 250,
      fx: { dmg: 1.12 },
      blurb: '+12% weapon damage in sectors.',
    },
    wtune4: {
      name: 'Weapon Tuning Kit IV',
      slot: 'mod',
      fam: 'wtune',
      tier: 4,
      eng: 45,
      cost: { plate: 56, circuitry: 28, core: 4, qubite: 12, lattice: 3 },
      xp: 600,
      fx: { dmg: 1.15 },
      blurb: '+15% weapon damage in sectors.',
    },
    wtune5: {
      name: 'Weapon Tuning Kit V',
      slot: 'mod',
      fam: 'wtune',
      tier: 5,
      eng: 60,
      cost: { plate: 96, circuitry: 48, core: 8, qubite: 24, lattice: 7, prism: 2, hcore: 2 },
      xp: 1500,
      fx: { dmg: 1.18 },
      blurb: '+18% weapon damage in sectors.',
    },
    sboost2: {
      name: 'Shield Booster II',
      slot: 'mod',
      fam: 'sboost',
      tier: 2,
      eng: 15,
      cost: { lens: 10, circuitry: 8, gas_nitrogen: 2 },
      xp: 100,
      fx: { sh: 1.16 },
      blurb: '+16% shield capacity in sectors.',
    },
    sboost3: {
      name: 'Shield Booster III',
      slot: 'mod',
      fam: 'sboost',
      tier: 3,
      eng: 30,
      cost: { lens: 24, circuitry: 16, core: 2, qubite: 6 },
      xp: 250,
      fx: { sh: 1.2 },
      blurb: '+20% shield capacity in sectors.',
    },
    sboost4: {
      name: 'Shield Booster IV',
      slot: 'mod',
      fam: 'sboost',
      tier: 4,
      eng: 45,
      cost: { lens: 42, circuitry: 28, core: 4, qubite: 12, lattice: 3 },
      xp: 600,
      fx: { sh: 1.25 },
      blurb: '+25% shield capacity in sectors.',
    },
    sboost5: {
      name: 'Shield Booster V',
      slot: 'mod',
      fam: 'sboost',
      tier: 5,
      eng: 60,
      cost: { lens: 72, circuitry: 48, core: 8, qubite: 24, lattice: 7, prism: 2, hcore: 2 },
      xp: 1500,
      fx: { sh: 1.3 },
      blurb: '+30% shield capacity in sectors.',
    },
    // crafted weapons (v23 weapon pass): fit in a gun slot (gun1 primary, gun2 secondary) and replace that gun in sectors; wdmg multiplies its damage
    plaser1: {
      name: 'Pulse Laser Mk I',
      slot: 'gun',
      wep: 'laser',
      fam: 'plaser',
      tier: 1,
      eng: 5,
      cost: { plate: 16, lens: 8, circuitry: 8 },
      xp: 80,
      fx: { wdmg: 1 },
      blurb: 'Your primary or secondary gun becomes a Pulse Laser in sectors.',
    },
    plaser2: {
      name: 'Pulse Laser Mk II',
      slot: 'gun',
      wep: 'laser',
      fam: 'plaser',
      tier: 2,
      eng: 15,
      cost: { plate: 32, lens: 16, circuitry: 16 },
      xp: 100,
      fx: { wdmg: 1.08 },
      blurb: 'Your primary or secondary gun becomes a Pulse Laser in sectors, +8% damage.',
    },
    plaser3: {
      name: 'Pulse Laser Mk III',
      slot: 'gun',
      wep: 'laser',
      fam: 'plaser',
      tier: 3,
      eng: 30,
      cost: { plate: 64, lens: 32, circuitry: 32, core: 2, qubite: 8 },
      xp: 250,
      fx: { wdmg: 1.16 },
      blurb: 'Your primary or secondary gun becomes a Pulse Laser in sectors, +16% damage.',
    },
    plaser4: {
      name: 'Pulse Laser Mk IV',
      slot: 'gun',
      wep: 'laser',
      fam: 'plaser',
      tier: 4,
      eng: 45,
      cost: { plate: 112, lens: 56, circuitry: 56, core: 4, qubite: 16, lattice: 4 },
      xp: 600,
      fx: { wdmg: 1.25 },
      blurb: 'Your primary or secondary gun becomes a Pulse Laser in sectors, +25% damage.',
    },
    plaser5: {
      name: 'Pulse Laser Mk V',
      slot: 'gun',
      wep: 'laser',
      fam: 'plaser',
      tier: 5,
      eng: 60,
      cost: { plate: 192, lens: 96, circuitry: 96, core: 8, qubite: 32, lattice: 10, prism: 4, hcore: 2 },
      xp: 1500,
      fx: { wdmg: 1.35 },
      blurb: 'Your primary or secondary gun becomes a Pulse Laser in sectors, +35% damage.',
    },
    acan1: {
      name: 'Autocannon Mk I',
      slot: 'gun',
      wep: 'kinetic',
      fam: 'acan',
      tier: 1,
      eng: 5,
      cost: { plate: 60, scrap: 50, circuitry: 20 },
      xp: 80,
      fx: { wdmg: 1 },
      blurb: 'Your primary or secondary gun becomes an Autocannon in sectors.',
    },
    acan2: {
      name: 'Autocannon Mk II',
      slot: 'gun',
      wep: 'kinetic',
      fam: 'acan',
      tier: 2,
      eng: 15,
      cost: { plate: 120, scrap: 100, circuitry: 40 },
      xp: 100,
      fx: { wdmg: 1.08 },
      blurb: 'Your primary or secondary gun becomes an Autocannon in sectors, +8% damage.',
    },
    acan3: {
      name: 'Autocannon Mk III',
      slot: 'gun',
      wep: 'kinetic',
      fam: 'acan',
      tier: 3,
      eng: 30,
      cost: { plate: 240, scrap: 200, circuitry: 80, core: 3, qubite: 6 },
      xp: 250,
      fx: { wdmg: 1.16 },
      blurb: 'Your primary or secondary gun becomes an Autocannon in sectors, +16% damage.',
    },
    acan4: {
      name: 'Autocannon Mk IV',
      slot: 'gun',
      wep: 'kinetic',
      fam: 'acan',
      tier: 4,
      eng: 45,
      cost: { plate: 420, scrap: 350, circuitry: 140, core: 6, qubite: 12, lattice: 3 },
      xp: 600,
      fx: { wdmg: 1.25 },
      blurb: 'Your primary or secondary gun becomes an Autocannon in sectors, +25% damage.',
    },
    acan5: {
      name: 'Autocannon Mk V',
      slot: 'gun',
      wep: 'kinetic',
      fam: 'acan',
      tier: 5,
      eng: 60,
      cost: { plate: 720, scrap: 600, circuitry: 240, core: 12, qubite: 24, lattice: 8, prism: 2, hcore: 4 },
      xp: 1500,
      fx: { wdmg: 1.35 },
      blurb: 'Your primary or secondary gun becomes an Autocannon in sectors, +35% damage.',
    },
    rpod1: {
      name: 'Rocket Pods Mk I',
      slot: 'gun',
      wep: 'rocket',
      fam: 'rpod',
      tier: 1,
      eng: 5,
      cost: { plate: 24, charge: 10, circuitry: 12 },
      xp: 80,
      fx: { wdmg: 1 },
      blurb: 'Your primary or secondary gun becomes a Rocket Pods in sectors.',
    },
    rpod2: {
      name: 'Rocket Pods Mk II',
      slot: 'gun',
      wep: 'rocket',
      fam: 'rpod',
      tier: 2,
      eng: 15,
      cost: { plate: 48, charge: 20, circuitry: 24 },
      xp: 100,
      fx: { wdmg: 1.08 },
      blurb: 'Your primary or secondary gun becomes a Rocket Pods in sectors, +8% damage.',
    },
    rpod3: {
      name: 'Rocket Pods Mk III',
      slot: 'gun',
      wep: 'rocket',
      fam: 'rpod',
      tier: 3,
      eng: 30,
      cost: { plate: 96, charge: 40, circuitry: 48, core: 3, qubite: 6 },
      xp: 250,
      fx: { wdmg: 1.16 },
      blurb: 'Your primary or secondary gun becomes a Rocket Pods in sectors, +16% damage.',
    },
    rpod4: {
      name: 'Rocket Pods Mk IV',
      slot: 'gun',
      wep: 'rocket',
      fam: 'rpod',
      tier: 4,
      eng: 45,
      cost: { plate: 168, charge: 70, circuitry: 84, core: 6, qubite: 12, lattice: 3 },
      xp: 600,
      fx: { wdmg: 1.25 },
      blurb: 'Your primary or secondary gun becomes a Rocket Pods in sectors, +25% damage.',
    },
    rpod5: {
      name: 'Rocket Pods Mk V',
      slot: 'gun',
      wep: 'rocket',
      fam: 'rpod',
      tier: 5,
      eng: 60,
      cost: { plate: 288, charge: 120, circuitry: 144, core: 12, qubite: 24, lattice: 8, prism: 3, hcore: 3 },
      xp: 1500,
      fx: { wdmg: 1.35 },
      blurb: 'Your primary or secondary gun becomes a Rocket Pods in sectors, +35% damage.',
    },
    mdrv1: {
      name: 'Mag Driver Mk I',
      slot: 'gun',
      wep: 'mag',
      fam: 'mdrv',
      tier: 1,
      eng: 5,
      cost: { plate: 60, lens: 16, charge: 8, circuitry: 20 },
      xp: 80,
      fx: { wdmg: 1 },
      blurb: 'Your primary or secondary gun becomes a Mag Driver in sectors.',
    },
    mdrv2: {
      name: 'Mag Driver Mk II',
      slot: 'gun',
      wep: 'mag',
      fam: 'mdrv',
      tier: 2,
      eng: 15,
      cost: { plate: 120, lens: 32, charge: 16, circuitry: 40 },
      xp: 100,
      fx: { wdmg: 1.08 },
      blurb: 'Your primary or secondary gun becomes a Mag Driver in sectors, +8% damage.',
    },
    mdrv3: {
      name: 'Mag Driver Mk III',
      slot: 'gun',
      wep: 'mag',
      fam: 'mdrv',
      tier: 3,
      eng: 30,
      cost: { plate: 240, lens: 64, charge: 32, circuitry: 80, core: 4, qubite: 10 },
      xp: 250,
      fx: { wdmg: 1.16 },
      blurb: 'Your primary or secondary gun becomes a Mag Driver in sectors, +16% damage.',
    },
    mdrv4: {
      name: 'Mag Driver Mk IV',
      slot: 'gun',
      wep: 'mag',
      fam: 'mdrv',
      tier: 4,
      eng: 45,
      cost: { plate: 420, lens: 112, charge: 56, circuitry: 140, core: 8, qubite: 20, lattice: 5 },
      xp: 600,
      fx: { wdmg: 1.25 },
      blurb: 'Your primary or secondary gun becomes a Mag Driver in sectors, +25% damage.',
    },
    mdrv5: {
      name: 'Mag Driver Mk V',
      slot: 'gun',
      wep: 'mag',
      fam: 'mdrv',
      tier: 5,
      eng: 60,
      cost: {
        plate: 720,
        lens: 192,
        charge: 96,
        circuitry: 240,
        core: 16,
        qubite: 40,
        lattice: 12,
        prism: 4,
        hcore: 4,
      },
      xp: 1500,
      fx: { wdmg: 1.35 },
      blurb: 'Your primary or secondary gun becomes a Mag Driver in sectors, +35% damage.',
    },
    sflak1: {
      name: 'Scatter Flak Mk I',
      slot: 'gun',
      wep: 'flak',
      fam: 'sflak',
      tier: 1,
      eng: 5,
      cost: { plate: 50, scrap: 45, circuitry: 16 },
      xp: 80,
      fx: { wdmg: 1 },
      blurb: 'Your primary or secondary gun becomes a Scatter Flak in sectors.',
    },
    sflak2: {
      name: 'Scatter Flak Mk II',
      slot: 'gun',
      wep: 'flak',
      fam: 'sflak',
      tier: 2,
      eng: 15,
      cost: { plate: 100, scrap: 90, circuitry: 32 },
      xp: 100,
      fx: { wdmg: 1.08 },
      blurb: 'Your primary or secondary gun becomes a Scatter Flak in sectors, +8% damage.',
    },
    sflak3: {
      name: 'Scatter Flak Mk III',
      slot: 'gun',
      wep: 'flak',
      fam: 'sflak',
      tier: 3,
      eng: 30,
      cost: { plate: 200, scrap: 180, circuitry: 64, core: 3, qubite: 6 },
      xp: 250,
      fx: { wdmg: 1.16 },
      blurb: 'Your primary or secondary gun becomes a Scatter Flak in sectors, +16% damage.',
    },
    sflak4: {
      name: 'Scatter Flak Mk IV',
      slot: 'gun',
      wep: 'flak',
      fam: 'sflak',
      tier: 4,
      eng: 45,
      cost: { plate: 350, scrap: 315, circuitry: 112, core: 6, qubite: 12, lattice: 3 },
      xp: 600,
      fx: { wdmg: 1.25 },
      blurb: 'Your primary or secondary gun becomes a Scatter Flak in sectors, +25% damage.',
    },
    sflak5: {
      name: 'Scatter Flak Mk V',
      slot: 'gun',
      wep: 'flak',
      fam: 'sflak',
      tier: 5,
      eng: 60,
      cost: { plate: 600, scrap: 540, circuitry: 192, core: 12, qubite: 24, lattice: 8, prism: 2, hcore: 4 },
      xp: 1500,
      fx: { wdmg: 1.35 },
      blurb: 'Your primary or secondary gun becomes a Scatter Flak in sectors, +35% damage.',
    },
    pmort1: {
      name: 'Plasma Mortar Mk I',
      slot: 'gun',
      wep: 'plasma',
      fam: 'pmort',
      tier: 1,
      eng: 5,
      cost: { plate: 28, lens: 10, charge: 12, circuitry: 14 },
      xp: 80,
      fx: { wdmg: 1 },
      blurb: 'Your primary or secondary gun becomes a Plasma Mortar in sectors.',
    },
    pmort2: {
      name: 'Plasma Mortar Mk II',
      slot: 'gun',
      wep: 'plasma',
      fam: 'pmort',
      tier: 2,
      eng: 15,
      cost: { plate: 56, lens: 20, charge: 24, circuitry: 28 },
      xp: 100,
      fx: { wdmg: 1.08 },
      blurb: 'Your primary or secondary gun becomes a Plasma Mortar in sectors, +8% damage.',
    },
    pmort3: {
      name: 'Plasma Mortar Mk III',
      slot: 'gun',
      wep: 'plasma',
      fam: 'pmort',
      tier: 3,
      eng: 30,
      cost: { plate: 112, lens: 40, charge: 48, circuitry: 56, core: 3, qubite: 8 },
      xp: 250,
      fx: { wdmg: 1.16 },
      blurb: 'Your primary or secondary gun becomes a Plasma Mortar in sectors, +16% damage.',
    },
    pmort4: {
      name: 'Plasma Mortar Mk IV',
      slot: 'gun',
      wep: 'plasma',
      fam: 'pmort',
      tier: 4,
      eng: 45,
      cost: { plate: 196, lens: 70, charge: 84, circuitry: 98, core: 6, qubite: 16, lattice: 4 },
      xp: 600,
      fx: { wdmg: 1.25 },
      blurb: 'Your primary or secondary gun becomes a Plasma Mortar in sectors, +25% damage.',
    },
    pmort5: {
      name: 'Plasma Mortar Mk V',
      slot: 'gun',
      wep: 'plasma',
      fam: 'pmort',
      tier: 5,
      eng: 60,
      cost: {
        plate: 336,
        lens: 120,
        charge: 144,
        circuitry: 168,
        core: 12,
        qubite: 32,
        lattice: 10,
        prism: 3,
        hcore: 4,
      },
      xp: 1500,
      fx: { wdmg: 1.35 },
      blurb: 'Your primary or secondary gun becomes a Plasma Mortar in sectors, +35% damage.',
    },
    aemit1: {
      name: 'Arc Emitter Mk I',
      slot: 'gun',
      wep: 'arc',
      fam: 'aemit',
      tier: 1,
      eng: 5,
      cost: { plate: 24, lens: 12, circuitry: 16 },
      xp: 80,
      fx: { wdmg: 1 },
      blurb: 'Your primary or secondary gun becomes an Arc Emitter in sectors.',
    },
    aemit2: {
      name: 'Arc Emitter Mk II',
      slot: 'gun',
      wep: 'arc',
      fam: 'aemit',
      tier: 2,
      eng: 15,
      cost: { plate: 48, lens: 24, circuitry: 32 },
      xp: 100,
      fx: { wdmg: 1.08 },
      blurb: 'Your primary or secondary gun becomes an Arc Emitter in sectors, +8% damage.',
    },
    aemit3: {
      name: 'Arc Emitter Mk III',
      slot: 'gun',
      wep: 'arc',
      fam: 'aemit',
      tier: 3,
      eng: 30,
      cost: { plate: 96, lens: 48, circuitry: 64, core: 3, qubite: 8 },
      xp: 250,
      fx: { wdmg: 1.16 },
      blurb: 'Your primary or secondary gun becomes an Arc Emitter in sectors, +16% damage.',
    },
    aemit4: {
      name: 'Arc Emitter Mk IV',
      slot: 'gun',
      wep: 'arc',
      fam: 'aemit',
      tier: 4,
      eng: 45,
      cost: { plate: 168, lens: 84, circuitry: 112, core: 6, qubite: 16, lattice: 4 },
      xp: 600,
      fx: { wdmg: 1.25 },
      blurb: 'Your primary or secondary gun becomes an Arc Emitter in sectors, +25% damage.',
    },
    aemit5: {
      name: 'Arc Emitter Mk V',
      slot: 'gun',
      wep: 'arc',
      fam: 'aemit',
      tier: 5,
      eng: 60,
      cost: { plate: 288, lens: 144, circuitry: 192, core: 12, qubite: 32, lattice: 10, prism: 4, hcore: 3 },
      xp: 1500,
      fx: { wdmg: 1.35 },
      blurb: 'Your primary or secondary gun becomes an Arc Emitter in sectors, +35% damage.',
    },
    rgat1: {
      name: 'Rotary Gatling Mk I',
      slot: 'gun',
      wep: 'gatling',
      fam: 'rgat',
      tier: 1,
      eng: 5,
      cost: { plate: 56, scrap: 48, circuitry: 18 },
      xp: 80,
      fx: { wdmg: 1 },
      blurb: 'Your primary or secondary gun becomes a Rotary Gatling in sectors.',
    },
    rgat2: {
      name: 'Rotary Gatling Mk II',
      slot: 'gun',
      wep: 'gatling',
      fam: 'rgat',
      tier: 2,
      eng: 15,
      cost: { plate: 112, scrap: 96, circuitry: 36 },
      xp: 100,
      fx: { wdmg: 1.08 },
      blurb: 'Your primary or secondary gun becomes a Rotary Gatling in sectors, +8% damage.',
    },
    rgat3: {
      name: 'Rotary Gatling Mk III',
      slot: 'gun',
      wep: 'gatling',
      fam: 'rgat',
      tier: 3,
      eng: 30,
      cost: { plate: 224, scrap: 192, circuitry: 72, core: 3, qubite: 6 },
      xp: 250,
      fx: { wdmg: 1.16 },
      blurb: 'Your primary or secondary gun becomes a Rotary Gatling in sectors, +16% damage.',
    },
    rgat4: {
      name: 'Rotary Gatling Mk IV',
      slot: 'gun',
      wep: 'gatling',
      fam: 'rgat',
      tier: 4,
      eng: 45,
      cost: { plate: 392, scrap: 336, circuitry: 126, core: 6, qubite: 12, lattice: 3 },
      xp: 600,
      fx: { wdmg: 1.25 },
      blurb: 'Your primary or secondary gun becomes a Rotary Gatling in sectors, +25% damage.',
    },
    rgat5: {
      name: 'Rotary Gatling Mk V',
      slot: 'gun',
      wep: 'gatling',
      fam: 'rgat',
      tier: 5,
      eng: 60,
      cost: { plate: 672, scrap: 576, circuitry: 216, core: 12, qubite: 24, lattice: 8, prism: 2, hcore: 4 },
      xp: 1500,
      fx: { wdmg: 1.35 },
      blurb: 'Your primary or secondary gun becomes a Rotary Gatling in sectors, +35% damage.',
    },
    mbeam1: {
      name: 'Nanite Repair Beam Mk I',
      slot: 'gun',
      wep: 'medbeam',
      fam: 'mbeam',
      tier: 1,
      eng: 5,
      cost: { plate: 30, lens: 18, circuitry: 16 },
      xp: 80,
      fx: { wdmg: 1 },
      blurb: 'Your primary or secondary gun becomes a Nanite Repair Beam in sectors.',
    },
    mbeam2: {
      name: 'Nanite Repair Beam Mk II',
      slot: 'gun',
      wep: 'medbeam',
      fam: 'mbeam',
      tier: 2,
      eng: 15,
      cost: { plate: 60, lens: 36, circuitry: 32 },
      xp: 100,
      fx: { wdmg: 1.08 },
      blurb: 'Your primary or secondary gun becomes a Nanite Repair Beam in sectors, +8% repair & damage.',
    },
    mbeam3: {
      name: 'Nanite Repair Beam Mk III',
      slot: 'gun',
      wep: 'medbeam',
      fam: 'mbeam',
      tier: 3,
      eng: 30,
      cost: { plate: 120, lens: 72, circuitry: 64, core: 3, qubite: 6 },
      xp: 250,
      fx: { wdmg: 1.16 },
      blurb: 'Your primary or secondary gun becomes a Nanite Repair Beam in sectors, +16% repair & damage.',
    },
    mbeam4: {
      name: 'Nanite Repair Beam Mk IV',
      slot: 'gun',
      wep: 'medbeam',
      fam: 'mbeam',
      tier: 4,
      eng: 45,
      cost: { plate: 210, lens: 126, circuitry: 112, core: 6, qubite: 12, lattice: 3 },
      xp: 600,
      fx: { wdmg: 1.25 },
      blurb: 'Your primary or secondary gun becomes a Nanite Repair Beam in sectors, +25% repair & damage.',
    },
    mbeam5: {
      name: 'Nanite Repair Beam Mk V',
      slot: 'gun',
      wep: 'medbeam',
      fam: 'mbeam',
      tier: 5,
      eng: 60,
      cost: { plate: 360, lens: 216, circuitry: 192, core: 12, qubite: 24, lattice: 8, prism: 4, hcore: 3 },
      xp: 1500,
      fx: { wdmg: 1.35 },
      blurb: 'Your primary or secondary gun becomes a Nanite Repair Beam in sectors, +35% repair & damage.',
    },
    rig1: {
      name: 'Fishing Rig Mk I',
      slot: 'tool',
      fam: 'rig',
      tier: 1,
      eng: 1,
      cost: { plate: 2 },
      xp: 4,
      fx: { fish: { t: 1, reel: 0.14, tens: 1, hook: 0.8, luck: 0, range: 140 } },
      blurb: 'Cast freely outside the Hub in tool mode. Tow the hook through gas clouds for bites.',
    },
    rig2: {
      name: 'Fishing Rig Mk II',
      slot: 'tool',
      fam: 'rig',
      tier: 2,
      eng: 10,
      cost: { plate: 14, lens: 4, scrap: 6 },
      xp: 60,
      fx: { fish: { t: 2, reel: 0.155, tens: 0.93, hook: 0.9, luck: 0.02, range: 160 } },
      blurb: 'Reels 11% faster, 7% less line strain, longer hook window, slightly better catches. Sectors only.',
    },
    rig3: {
      name: 'Fishing Rig Mk III',
      slot: 'tool',
      fam: 'rig',
      tier: 3,
      eng: 25,
      cost: { plate: 20, lens: 10, circuitry: 8, core: 1, pearlPigment: 1 },
      xp: 180,
      fx: { fish: { t: 3, reel: 0.17, tens: 0.86, hook: 1, luck: 0.04, range: 180 } },
      blurb: 'Reels 21% faster, 14% less line strain, 1 s hook window, better catches. Sectors only.',
    },
    rig4: {
      name: 'Fishing Rig Mk IV',
      slot: 'tool',
      fam: 'rig',
      tier: 4,
      eng: 40,
      cost: { plate: 28, lens: 18, core: 2, qubite: 10, lattice: 2, pearlPigment: 2 },
      xp: 500,
      fx: { fish: { t: 4, reel: 0.19, tens: 0.79, hook: 1.1, luck: 0.07, range: 200 } },
      blurb: 'Reels 36% faster, 21% less line strain, 1.1 s hook window, much better catches. Sectors only.',
    },
    rig5: {
      name: 'Fishing Rig Mk V',
      slot: 'tool',
      fam: 'rig',
      tier: 5,
      eng: 55,
      cost: { plate: 36, lens: 26, core: 4, qubite: 24, lattice: 5, prism: 2, hcore: 1, pearlPigment: 3 },
      xp: 1400,
      fx: { fish: { t: 5, reel: 0.21, tens: 0.72, hook: 1.25, luck: 0.1, range: 220 } },
      blurb: 'Reels 50% faster, 28% less line strain, 1.25 s hook window, the best catches. Sectors only.',
    },
    scoop1: {
      name: 'Fuel Scoop Mk I',
      slot: 'tool',
      fam: 'scoop',
      tier: 1,
      eng: 1,
      cost: { plate: 2, lens: 1 },
      xp: 6,
      fx: { scoop: { t: 1, cd: 1050, bonus: 0 } },
      blurb: 'Skim nebula gas clouds in sectors ([K] or Tool Mode + LMB). 1.05 s cycle. Rare seeds scale with Botany.',
    },
    scoop2: {
      name: 'Fuel Scoop Mk II',
      slot: 'tool',
      fam: 'scoop',
      tier: 2,
      eng: 10,
      cost: { plate: 16, lens: 6, circuitry: 3, gas_ion: 2 },
      xp: 60,
      fx: { scoop: { t: 2, cd: 920, bonus: 0.18 } },
      blurb: 'Skims 12% faster (0.92 s cycle), +18% bonus gas canister chance. Rare seeds scale with Botany.',
    },
    scoop3: {
      name: 'Fuel Scoop Mk III',
      slot: 'tool',
      fam: 'scoop',
      tier: 3,
      eng: 25,
      cost: { plate: 24, lens: 12, circuitry: 8, core: 1, gas_velvet: 2, gas_amber: 2 },
      xp: 180,
      fx: { scoop: { t: 3, cd: 800, bonus: 0.35 } },
      blurb: 'Pressurized manifold (0.80 s cycle), +35% bonus gas canister chance. Rare seeds scale with Botany.',
    },
    scoop4: {
      name: 'Fuel Scoop Mk IV',
      slot: 'tool',
      fam: 'scoop',
      tier: 4,
      eng: 40,
      cost: { plate: 36, lens: 24, core: 2, qubite: 8, lattice: 2, gas_slag: 2, liquidNitrogen: 1 },
      xp: 500,
      fx: { scoop: { t: 4, cd: 680, bonus: 0.55 } },
      blurb: 'Vortex intake array (0.68 s cycle), +55% bonus gas canister chance. Rare seeds scale with Botany.',
    },
    scoop5: {
      name: 'Fuel Scoop Mk V',
      slot: 'tool',
      fam: 'scoop',
      tier: 5,
      eng: 55,
      cost: { plate: 48, lens: 40, core: 4, qubite: 20, lattice: 5, prism: 2, hcore: 1, gas_aether: 2, gas_void: 1 },
      xp: 1400,
      fx: { scoop: { t: 5, cd: 560, bonus: 0.8 } },
      blurb: 'Singularity collector (0.56 s cycle), +80% bonus gas canister chance. Rare seeds scale with Botany.',
    },
    lattice: {
      name: 'Qubite lattice',
      slot: null,
      part: true,
      eng: 35,
      cost: { qubite: 5, lens: 2, circuitry: 2 },
      xp: 70,
      blurb: 'A component for Tier IV and V modules.',
    },
  };
  const FISH = {
    'haven_crumbpod': {
      'n': 'Crumbpod',
      's': 'haven',
      'r': 'common',
      'l': 1,
      'v': 10,
      'z': 'tiny',
      'c': ['#c5a679', '#615447'],
      'f': 'Small enough to lose in a glove. Large enough to object.',
      'x': 'A squat seed-shaped block with two button eyes and four short paddle fins; no glow.',
      'b': 'Taps the line twice before curling its fins against its belly.',
      'h': 'Nests in shallow pockets of Haven asteroids.',
    },
    'haven_pillowfin': {
      'n': 'Pillowfin',
      's': 'haven',
      'r': 'common',
      'l': 2,
      'v': 10,
      'z': 'small',
      'c': ['#e2cfac', '#a88870'],
      'f': 'Looks comfortable. Refuses to be useful.',
      'x': 'A broad cushion of cubes with one scalloped tail, two eyes and no other fins; no glow.',
      'b': 'Leans steadily against the line until it tires.',
      'h': "Drifts above the flat faces of Haven's biggest asteroids.",
    },
    'haven_buttonwhorl': {
      'n': 'Buttonwhorl',
      's': 'haven',
      'r': 'common',
      'l': 4,
      'v': 10,
      'z': 'tiny',
      'c': ['#d9c88b', '#666d79', '#fff1bb'],
      'f': 'Always takes the long way around.',
      'x': 'A flat square spiral with one central eye and six edge nubs; its center glows pale yellow.',
      'b': 'Turns in slow circles that gently wind the line.',
      'h': "Gathers around the Haven gate's frame.",
    },
    'haven_peachskip': {
      'n': 'Peachskip',
      's': 'haven',
      'r': 'common',
      'l': 6,
      'v': 11,
      'z': 'small',
      'c': ['#dca18a', '#796856'],
      'f': 'A poor listener with excellent balance.',
      'x': 'An upright wedge with two long side fins, three eyes and a forked block tail; no glow.',
      'b': 'Makes one short sideways hop whenever the line tightens.',
      'h': "Shelters under overhangs in Haven's rock clusters.",
    },
    'haven_lintbell': {
      'n': 'Lintbell',
      's': 'haven',
      'r': 'common',
      'l': 8,
      'v': 11,
      'z': 'small',
      'c': ['#c8c2ba', '#807888'],
      'f': 'Pilots have stopped trying to sweep these up.',
      'x': 'An open-bottomed cube bell with eight dangling square tassels and two eyes on top; no glow.',
      'b': 'Folds its tassels and drifts toward the pull.',
      'h': "Floats in the shade of Haven's derelict capital ships.",
    },
    'haven_teacrest': {
      'n': 'Teacrest',
      's': 'haven',
      'r': 'uncommon',
      'l': 10,
      'v': 25,
      'z': 'medium',
      'c': ['#c9b17b', '#f1ddae'],
      'f': 'Has the posture of someone waiting for a break.',
      'x': 'A low domed body with a tall stepped crest, two side eyes and three rear fins; no glow.',
      'b': 'Raises its crest and pulls in three gentle pulses.',
      'h': 'Rests in the hollows of Haven asteroids.',
    },
    'haven_mittenray': {
      'n': 'Mittenray',
      's': 'haven',
      'r': 'uncommon',
      'l': 12,
      'v': 25,
      'z': 'medium',
      'c': ['#a7b19a', '#596451'],
      'f': 'Gets a firm grip on absolutely nothing.',
      'x': 'A mitten-shaped slab with a thumb lobe, two underside eyes and one square rear paddle; no glow.',
      'b': 'Spreads flat against the pull before turning edge-on.',
      'h': 'Sifts dust along Ferrite seams in Haven.',
    },
    'haven_nubbock': {
      'n': 'Nubbock',
      's': 'haven',
      'r': 'uncommon',
      'l': 14,
      'v': 25,
      'z': 'medium',
      'c': ['#b9a190', '#6f5c50'],
      'f': 'Still convinced there is a floor.',
      'x': 'A short cuboid trunk with four chunky feet, two stalk eyes and no fins; no glow.',
      'b': 'Walks its feet through empty space in time with the reel.',
      'h': 'Loiters in the gaps between neighbouring asteroids.',
    },
    'haven_lanternloaf': {
      'n': 'Lanternloaf',
      's': 'haven',
      'r': 'uncommon',
      'l': 16,
      'v': 25,
      'z': 'large',
      'c': ['#d9bd73', '#fff0b4', '#86794f'],
      'f': 'Bright company for a quiet shift.',
      'x': 'A long bread-shaped prism with two eyes and five dorsal light blocks; two small fins sit underneath.',
      'b': 'Glides toward the ship, then pauses for one slow tug.',
      'h': 'Hovers in the broad mouths of Haven asteroid tunnels.',
    },
    'haven_apronwing': {
      'n': 'Apronwing',
      's': 'haven',
      'r': 'rare',
      'l': 19,
      'v': 65,
      'z': 'large',
      'c': ['#c2b4cc', '#f0d6b7'],
      'f': 'Someone always mistakes it for loose laundry.',
      'x': 'A broad triangular sheet with two eyes at its narrow tip and three square tabs along its trailing edge; no glow.',
      'b': 'Cups its body against the line, then relaxes in a regular rhythm.',
      'h': "Circles the hull of Haven's derelict capital ships.",
    },
    'haven_velvetknuckle': {
      'n': 'Velvetknuckle',
      's': 'haven',
      'r': 'rare',
      'l': 22,
      'v': 70,
      'z': 'large',
      'c': ['#9c829c', '#dcc9bd'],
      'f': 'A handshake best taken slowly.',
      'x': 'A curved chain of five thick cubes ending in a blunt fist, with two eyes and two tiny tail fins; no glow.',
      'b': 'Uncoils one joint at a time before giving a single firm pull.',
      'h': "Rests in the deepest shaded hollows of Haven's rocks.",
    },
    'haven_porchback': {
      'n': 'Porchback',
      's': 'haven',
      'r': 'legendary',
      'l': 25,
      'v': 145,
      'z': 'huge',
      'c': ['#bda17a', '#736b58', '#ead59b'],
      'f': 'Enough back for everyone to lean on.',
      'x': 'A wide table-shaped shell on six stubby legs, with two eyes and a short fan tail; warm square spots glow on its back.',
      'b': 'Holds steady like a loaded crate before yielding in long, patient glides.',
      'h': "Drifts over the sunlit side of Haven's largest asteroids.",
    },
    'drift_rivetgill': {
      'n': 'Rivetgill',
      's': 'drift',
      'r': 'common',
      'l': 10,
      'v': 30,
      'z': 'small',
      'c': ['#8c7566', '#b8a598'],
      'f': 'Every seam has a tenant.',
      'x': 'A narrow bar with three square gill flaps on one side, two eyes on the other and a single tail fin; no glow.',
      'b': 'Pulls in short bursts that always favor the same side.',
      'h': 'Shelters in doorway seams inside derelict capital ships in The Drift.',
    },
    'drift_crookmantle': {
      'n': 'Crookmantle',
      's': 'drift',
      'r': 'common',
      'l': 12,
      'v': 30,
      'z': 'small',
      'c': ['#73644f', '#b28b45'],
      'f': 'The empty hood is looking back.',
      'x': 'A bent hood of cubes with four equal arms and one off-center eye; its inner rim glows dull amber.',
      'b': 'Lets the line slacken before pulling sharply downward.',
      'h': 'Hangs beneath broken plates on pirate wrecks in The Drift.',
    },
    'drift_sootspindle': {
      'n': 'Sootspindle',
      's': 'drift',
      'r': 'common',
      'l': 15,
      'v': 30,
      'z': 'tiny',
      'c': ['#494b50', '#a8a18b'],
      'f': 'Hard to tell which end has changed its mind.',
      'x': 'A thin double cone with two eyes at opposite tips and three tiny middle fins; no glow.',
      'b': 'Reverses direction without turning its body.',
      'h': 'Threads through exposed circuitry in Drift wrecks.',
    },
    'drift_latchling': {
      'n': 'Latchling',
      's': 'drift',
      'r': 'common',
      'l': 18,
      'v': 35,
      'z': 'small',
      'c': ['#927c55', '#484d4c'],
      'f': 'Fits corners nobody measured.',
      'x': 'An angular bracket with six square toes, two eyes inside the bend and no fins; no glow.',
      'b': 'Holds still, then releases into a quick backward jerk.',
      'h': 'Clings to container corners inside Drift derelicts.',
    },
    'drift_tarnishsail': {
      'n': 'Tarnishsail',
      's': 'drift',
      'r': 'common',
      'l': 20,
      'v': 35,
      'z': 'medium',
      'c': ['#aaa18a', '#605956'],
      'f': 'There is always one more eye than you remember.',
      'x': 'A diamond sheet with two unequal tails, four eyes along one edge and no limbs; no glow.',
      'b': 'Folds diagonally and pulls in uneven sweeps.',
      'h': "Floats between asteroids near the Drift's gate to the Hub.",
    },
    'drift_shimgrazer': {
      'n': 'Shimgrazer',
      's': 'drift',
      'r': 'uncommon',
      'l': 24,
      'v': 70,
      'z': 'medium',
      'c': ['#9e826d', '#535b64'],
      'f': 'The seam looks cleaner after it passes.',
      'x': 'A stepped staircase body with two underside paddles, two eyes and a long rigid square snout; no glow.',
      'b': 'Ratchets backward in tiny pulls that end in sudden stillness.',
      'h': "Scrapes along ore seams in the Drift's hollow rocks.",
    },
    'drift_gasketcoil': {
      'n': 'Gasketcoil',
      's': 'drift',
      'r': 'uncommon',
      'l': 27,
      'v': 75,
      'z': 'medium',
      'c': ['#67716b', '#b0a889'],
      'f': 'Never quite closes the gap.',
      'x': 'An open square loop with a bulb at each end, one eye per bulb and four inner fins; no glow.',
      'b': 'Narrows its loop under tension and springs wide when the line eases.',
      'h': 'Loops around breached frames inside Drift derelicts.',
    },
    'drift_offsetdrum': {
      'n': 'Offsetdrum',
      's': 'drift',
      'r': 'uncommon',
      'l': 30,
      'v': 75,
      'z': 'large',
      'c': ['#80624c', '#c09850', '#4c4f57'],
      'f': 'The second beat is always late.',
      'x': 'Two unequal block drums joined by a narrow stalk, with three eyes and two small stabilizer fins; a slit glows amber.',
      'b': 'Makes two light tugs followed by one heavy sideways pull.',
      'h': 'Lingers above pirate wrecks in The Drift.',
    },
    'drift_chimneyfrond': {
      'n': 'Chimneyfrond',
      's': 'drift',
      'r': 'uncommon',
      'l': 33,
      'v': 80,
      'z': 'large',
      'c': ['#6e776b', '#a3a38a'],
      'f': 'Nobody installed it. Nobody has removed it.',
      'x': 'A hollow rectangular stalk topped by seven broad leaves, with two recessed eyes and no fins; no glow.',
      'b': 'Draws its leaves inward and climbs the line in hesitant pulses.',
      'h': 'Rises from broken exhaust openings on Drift derelicts.',
    },
    'drift_mottlefork': {
      'n': 'Mottlefork',
      's': 'drift',
      'r': 'rare',
      'l': 37,
      'v': 205,
      'z': 'large',
      'c': ['#8f8b70', '#555261'],
      'f': 'Both halves appear to disagree.',
      'x': 'A long tuning-fork silhouette with two eyes at different heights and three fins beneath the stem; no glow.',
      'b': 'Pulls one prong sideways while the other stays pointed at the ship.',
      'h': "Lies among slabs in the Drift's asteroid clusters.",
    },
    'drift_pleatstalker': {
      'n': 'Pleatstalker',
      's': 'drift',
      'r': 'rare',
      'l': 41,
      'v': 215,
      'z': 'large',
      'c': ['#8d786b', '#beb49c'],
      'f': 'It was thinner when it came through the door.',
      'x': 'An accordion of six upright plates with four feet and two eyes on the rearmost plate; no glow.',
      'b': 'Compresses without moving its head, then extends in a long tug.',
      'h': 'Waits behind bulkheads inside Drift capital ship wrecks.',
    },
    'drift_keelwander': {
      'n': 'Keelwander',
      's': 'drift',
      'r': 'legendary',
      'l': 45,
      'v': 445,
      'z': 'huge',
      'c': ['#5b6265', '#94775b', '#b39663'],
      'f': 'Keeps pace with ships that stopped moving years ago.',
      'x': 'A deep crescent keel with nine short ribs, one eye in each tip and four broad rear fins; faint amber points glow along the ribs.',
      'b': 'Swings its full body across the line in slow, mismatched arcs.',
      'h': 'Follows the underside of derelict capital ships in The Drift.',
    },
    'rim_hushkite': {
      'n': 'Hushkite',
      's': 'rim',
      'r': 'common',
      'l': 30,
      'v': 50,
      'z': 'small',
      'c': ['#30323e', '#8a5cff'],
      'f': 'The space inside it looks unusually deep.',
      'x': 'A narrow triangular frame with an empty center, two corner eyes and one trailing ribbon of cubes; violet tips glow.',
      'b': 'Turns edge-on and holds the line at a steady, light tension.',
      'h': 'Hovers between the dense rock clusters of Black Rim.',
    },
    'rim_rednotch': {
      'n': 'Rednotch',
      's': 'rim',
      'r': 'common',
      'l': 32,
      'v': 50,
      'z': 'tiny',
      'c': ['#8a1f2b', '#4e4550'],
      'f': 'A small mark where the light stops.',
      'x': 'A thick chevron with one recessed eye and two rear square fins; its cut edge glows dark red.',
      'b': 'Pulls once toward the sun and then remains perfectly still.',
      'h': "Rests in cracks on asteroids facing Black Rim's red sun.",
    },
    'rim_veilcomb': {
      'n': 'Veilcomb',
      's': 'rim',
      'r': 'common',
      'l': 34,
      'v': 50,
      'z': 'small',
      'c': ['#8a5cff', '#4b415e'],
      'f': 'Count the gaps. The teeth are distracting.',
      'x': 'A comb of five long square teeth beneath a flat bar, with two eyes and no fins; violet light sits between the teeth.',
      'b': 'Lets tension travel across its teeth before answering with a soft tug.',
      'h': 'Hangs below overhangs near Qubite seams in Black Rim.',
    },
    'rim_siltprism': {
      'n': 'Siltprism',
      's': 'rim',
      'r': 'common',
      'l': 36,
      'v': 55,
      'z': 'medium',
      'c': ['#71434b', '#a13344', '#3d3a48'],
      'f': 'Never shows you the same face twice in a row.',
      'x': 'A tall three-sided stepped prism with one eye per face and three short basal fins; dull red corners glow.',
      'b': 'Rotates in precise thirds while resisting the reel.',
      'h': 'Drifts just above the shadowed surfaces of Black Rim asteroids.',
    },
    'rim_palesocket': {
      'n': 'Palesocket',
      's': 'rim',
      'r': 'common',
      'l': 38,
      'v': 55,
      'z': 'small',
      'c': ['#b5abbf', '#8a5cff', '#484253'],
      'f': 'Something appears to be missing. It seems content.',
      'x': 'A square cup with four inward hooks, one eye at its base and two outside paddles; its rim glows violet.',
      'b': 'Closes its hooks around empty space and draws away in measured steps.',
      'h': "Shelters in hollow rocks near Black Rim's gate.",
    },
    'rim_foldmorrow': {
      'n': 'Foldmorrow',
      's': 'rim',
      'r': 'uncommon',
      'l': 41,
      'v': 115,
      'z': 'medium',
      'c': ['#5b4654', '#8a1f2b'],
      'f': 'It takes its time becoming visible.',
      'x': 'Three broad plates folded into a zigzag, with two underside eyes and four short end fins; red seams glow.',
      'b': 'Opens one fold at a time, pulling harder with each opening.',
      'h': 'Floats along the dark sides of Black Rim rock clusters.',
    },
    'rim_needlechoir': {
      'n': 'Needlechoir',
      's': 'rim',
      'r': 'uncommon',
      'l': 44,
      'v': 120,
      'z': 'medium',
      'c': ['#8a5cff', '#797187', '#34343f'],
      'f': 'Six points. No obvious front.',
      'x': 'A central block with six unequal needle-like voxel arms, two eyes and no fins; violet dots glow at the arm tips.',
      'b': 'Answers each reel movement with six faint, evenly spaced taps.',
      'h': 'Gathers above violet Qubite seams in Black Rim.',
    },
    'rim_umberscreen': {
      'n': 'Umberscreen',
      's': 'rim',
      'r': 'uncommon',
      'l': 47,
      'v': 125,
      'z': 'large',
      'c': ['#58434a', '#8a1f2b', '#b997a3'],
      'f': 'The sun is still there when it moves.',
      'x': 'A rectangular fan of eight vertical strips with two eyes on a central hinge and no limbs; the hinge glows red.',
      'b': 'Closes slowly across the line before spreading wide in a heavy pull.',
      'h': "Faces the red sun from gaps in Black Rim's rock clusters.",
    },
    'rim_hollowbead': {
      'n': 'Hollowbead',
      's': 'rim',
      'r': 'uncommon',
      'l': 50,
      'v': 130,
      'z': 'medium',
      'c': ['#8a5cff', '#474254'],
      'f': 'All three pieces come back on the same line.',
      'x': 'Three separated-looking cubic lobes linked by thin stalks, with one eye on the middle lobe and two end fins; violet cores glow.',
      'b': 'Moves its lobes one after another, making the pull arrive in three stages.',
      'h': 'Passes through narrow asteroid tunnels in Black Rim.',
    },
    'rim_stillcairn': {
      'n': 'Stillcairn',
      's': 'rim',
      'r': 'rare',
      'l': 53,
      'v': 330,
      'z': 'large',
      'c': ['#746776', '#8a1f2b', '#383644'],
      'f': 'You may have flown past this one already.',
      'x': 'A leaning stack of seven square slabs on four tapering legs, with two low eyes and no fins; red lines glow under the slabs.',
      'b': 'Resists without a twitch, then slides forward in one long movement.',
      'h': "Settles among dense boulders beside Black Rim's Qubite seams.",
    },
    'rim_vesperglass': {
      'n': 'Vesperglass',
      's': 'rim',
      'r': 'rare',
      'l': 56,
      'v': 345,
      'z': 'large',
      'c': ['#a99cbe', '#8a5cff', '#51485e'],
      'f': 'You can see through it. That has not helped.',
      'x': 'An upright hourglass of translucent cubes with four side eyes and one broad bottom fin; violet edges glow.',
      'b': 'Alternates between long motionless holds and a sudden upward pull.',
      'h': "Drifts in the open gaps beyond Black Rim's asteroid shadows.",
    },
    'rim_farwake': {
      'n': 'Farwake',
      's': 'rim',
      'r': 'legendary',
      'l': 60,
      'v': 720,
      'z': 'huge',
      'c': ['#8a1f2b', '#8a5cff', '#292a36'],
      'f': 'The rocks stop looking large when it passes.',
      'x': 'A long rectangular arch carried by eight downward fins, with two tiny eyes under its crown; red inner blocks and violet tips glow.',
      'b': 'Draws the line into a wide arc, pauses, then slowly changes direction.',
      'h': "Moves behind the largest rock clusters under Black Rim's red sun.",
    },
    'junk_cargo_tab': {
      'n': 'Cargo Tab',
      's': 'haven',
      'r': 'junk',
      'l': 1,
      'v': 1,
      'z': 'tiny',
      'c': ['#d7c9a5', '#68635a'],
      'f': 'Somewhere, a crate has become anonymous.',
      'x': 'A flat square of cream-colored cubes with a clipped corner and a dark stamped square.',
      'b': 'Flutters lightly until the line pulls it flat.',
      'h': "Catches in shallow cracks near Haven's gate to the Hub.",
    },
    'junk_bent_clip': {
      'n': 'Bent Clip',
      's': 'haven',
      'r': 'junk',
      'l': 1,
      'v': 0,
      'z': 'tiny',
      'c': ['#96918b', '#655e56'],
      'f': 'Still holds two things together, if neither matters.',
      'x': 'A dull gray U-shaped strip with one bent end and no glow.',
      'b': 'Spins freely without fighting the reel.',
      'h': "Drifts between Haven's gate and the nearest asteroids.",
    },
    'junk_packing_block': {
      'n': 'Packing Block',
      's': 'haven',
      'r': 'junk',
      'l': 1,
      'v': 0,
      'z': 'small',
      'c': ['#d6c9b0', '#8d7967'],
      'f': 'Light cargo. Very light cargo.',
      'x': 'A pale cube with three square dents and a brown corner stain.',
      'b': 'Bobs twice and follows the line without resistance.',
      'h': 'Rests in the mouths of Haven asteroid hollows.',
    },
    'junk_blind_gauge': {
      'n': 'Blind Gauge',
      's': 'drift',
      'r': 'junk',
      'l': 1,
      'v': 1,
      'z': 'small',
      'c': ['#726a5d', '#282e32'],
      'f': 'The needle still says everything is fine.',
      'x': 'A square metal case with a black face and one crooked needle.',
      'b': 'Catches the pull on its broad face before rolling sideways.',
      'h': 'Lodges under torn plates on pirate wrecks in The Drift.',
    },
    'junk_frayed_sleeve': {
      'n': 'Frayed Sleeve',
      's': 'drift',
      'r': 'junk',
      'l': 1,
      'v': 0,
      'z': 'small',
      'c': ['#8b7767', '#49484d'],
      'f': 'Whatever ran through it has moved on.',
      'x': 'A hollow tube of brown cubes with four ragged strips at one end.',
      'b': 'Stretches straight and then twists around the line.',
      'h': 'Hangs from broken doorframes inside Drift derelicts.',
    },
    'junk_loose_spacer': {
      'n': 'Loose Spacer',
      's': 'drift',
      'r': 'junk',
      'l': 1,
      'v': 1,
      'z': 'tiny',
      'c': ['#9e7458', '#626166'],
      'f': 'Important once. Spare ever since.',
      'x': 'A thick square washer with an uneven hole and a rust-colored edge.',
      'b': 'Turns slowly with no change in tension.',
      'h': 'Collects in dust beneath containers in The Drift.',
    },
    'junk_blank_marker': {
      'n': 'Blank Marker',
      's': 'rim',
      'r': 'junk',
      'l': 1,
      'v': 0,
      'z': 'small',
      'c': ['#383541', '#8a5cff'],
      'f': 'No destination left to read.',
      'x': 'A dark square plate with two violet corner squares and a scraped center.',
      'b': 'Holds edge-on until it flips flat against the pull.',
      'h': "Lies among fragments near Black Rim's gate.",
    },
    'junk_split_shroud': {
      'n': 'Split Shroud',
      's': 'rim',
      'r': 'junk',
      'l': 1,
      'v': 1,
      'z': 'medium',
      'c': ['#8a1f2b', '#4b4751'],
      'f': 'One half of something no longer nearby.',
      'x': 'A curved block panel with a stepped crack and a dull red inner face.',
      'b': 'Swings heavily from side to side as it rises.',
      'h': "Rests against rocks under Black Rim's red sun.",
    },
    'junk_empty_mount': {
      'n': 'Empty Mount',
      's': 'rim',
      'r': 'junk',
      'l': 1,
      'v': 0,
      'z': 'small',
      'c': ['#34323c', '#8a5cff'],
      'f': 'The expensive part is elsewhere.',
      'x': 'A rectangular black socket with four blunt posts and violet dust in its recess.',
      'b': 'Tugs once when it turns and then hangs quietly.',
      'h': 'Drifts beside Qubite-bearing asteroids in Black Rim.',
    },
  };
  // ---------- fishing (v30): a Fishing Rig in the tool slot casts a line in tool mode. Creatures bite in gas clouds in Haven
  // (cozy), the Drift (slightly wrong) and Black Rim (eerie); each needs a Fishing level. Junk is never kept. Values: BALANCE.md
  // (about 60% of mining value a minute at 2 catches a minute); FISH_SELL is the share of that the Hub station pays in credits.
  const FISH_KEYS = Object.keys(FISH).filter(k => FISH[k].r !== 'junk');
  for (const k in FISH) NAMES2[k] = FISH[k].n;
  for (const k of FISH_KEYS) VALUE[k] = FISH[k].v;
  Object.assign(VALUE, { rig1: 60, rig2: 270, rig3: 730, rig4: 1780, rig5: 6980 });
  Object.assign(VALUE, { scoop1: 65, scoop2: 280, scoop3: 760, scoop4: 1850, scoop5: 7200 });
  FLAVOR.rig1 = {
    f: 'A line, a hook and a great deal of patience.',
    x: 'A Fishing Rig bolted where the mining laser used to sit. The reel clicks a little. The creatures do not seem to mind.',
  };
  FLAVOR.scoop1 = {
    f: 'A wide funnel, a cold tank, and a cloud willing to share.',
    x: 'A Fuel Scoop bolted to the tool hardpoint. Fly straight into a glowing nebula cloud and let the intake hum.',
  };
  FLAVOR.scoop2 = {
    f: 'Baffled intake vanes that waste far less vapor.',
    x: 'Pressurized baffles compress thin nebula mist before it can drift back out the throat.',
  };
  FLAVOR.scoop3 = {
    f: 'Aetherium-lined ducting built for hot plasma clouds.',
    x: 'Flux coils pull ionized mist straight toward the collector ring, catching stray seed pods along the way.',
  };
  FLAVOR.scoop4 = {
    f: 'A controlled whirlpool mounted on the nose.',
    x: 'Solarium field rings spin incoming nebula gas into a tight vortex, filling canisters two at a time.',
  };
  FLAVOR.scoop5 = {
    f: 'Drinks clouds dry before the rest of the wing arrives.',
    x: 'Prismatic Qubite and a Voidstone Core anchor a micro-singularity throat. Nothing drifting inside a nebula stays outside for long.',
  };
  const FISH_SELL = 0.65,
    FISH_JUNK = 0.08,
    FISH_WAIT = [8, 17],
    FISH_TIMEOUT = 60,
    FISH_SNAP = 1.3,
    FISH_XP = { quarry: 80, haven: 80, abyss: 150, drift: 260, foundry: 360, reach: 440, rim: 520 },
    FISH_POOL = { quarry: 'haven', abyss: 'haven', foundry: 'drift', reach: 'rim' },
    fishSec = sec => FISH_POOL[sec] || sec,
    FISH_RAR = {
      junk: { pull: 0.12, xp: 0.3, odds: 0 },
      common: { pull: 0.34, xp: 1, odds: 0.6 },
      uncommon: { pull: 0.5, xp: 1.6, odds: 0.28 },
      rare: { pull: 0.66, xp: 3, odds: 0.1 },
      legendary: { pull: 0.82, xp: 6, odds: 0.02 },
    };
  const fishPrice = k => (FISH[k] && FISH[k].r !== 'junk' ? Math.max(1, Math.floor(FISH[k].v * FISH_SELL)) : 0);
  const fishXP = k => {
    const f = FISH[k];
    return f ? Math.round((FISH_XP[f.s] || 0) * FISH_RAR[f.r].xp * (1 + f.l / 100)) : 0;
  };
  // lowest Fishing level that catches anything but junk in a sector
  const fishMin = sec => {
    const s = fishSec(sec);
    const lvls = Object.values(FISH)
      .filter(f => f.s === s && f.r !== 'junk')
      .map(f => f.l);
    return lvls.length ? Math.min(...lvls) : 1;
  };
  // what bites: junk now and then, else a rarity (a better rig shifts the odds up); a creature above your level is replaced by
  // one of the next rarity down that you can land, and with none at all you snag junk
  function fishRoll(sec, lvl, luck, R) {
    const s = fishSec(sec),
      all = Object.keys(FISH).filter(k => FISH[k].s === s),
      pk = a => a[Math.min(a.length - 1, Math.floor(R() * a.length))],
      junk = () => pk(all.filter(k => FISH[k].r === 'junk'));
    if (!all.length) return null;
    if (R() < FISH_JUNK * Math.max(0, 1 - luck * 4)) return junk();
    const order = ['legendary', 'rare', 'uncommon', 'common'],
      w = { legendary: 0.02 * (1 + luck * 6), rare: 0.1 * (1 + luck * 3), uncommon: 0.28 };
    let x = R(),
      r = 'common';
    for (const k of order.slice(0, 3)) {
      if (x < w[k]) {
        r = k;
        break;
      }
      x -= w[k];
    }
    for (let i = order.indexOf(r); i < 4; i++) {
      const a = all.filter(k => FISH[k].r === order[i] && FISH[k].l <= lvl);
      if (a.length) return pk(a);
    }
    return junk();
  }
  // how hard a hooked creature pulls at fight time t (0 to 1): each one has its own rhythm of surges
  function fishHookWindow(rig, flog = {}) {
    return rig.hook + 0.15 + (FISH_KEYS.some(k => (flog || {})[k] > 0) ? 0 : 0.35);
  }
  function fishPull(k, t) {
    const f = FISH[k];
    if (!f) return 0;
    let h = 0;
    for (let i = 0; i < k.length; i++) h = Math.imul(h ^ k.charCodeAt(i), 16777619) >>> 0;
    const w1 = 0.6 + ((h % 97) / 97) * 1.1,
      w2 = 1.7 + (((h >>> 8) % 89) / 89) * 1.6,
      ph = (((h >>> 16) % 100) / 100) * 6.283;
    return clamp(
      FISH_RAR[f.r].pull * (0.5 + 0.75 * Math.pow(Math.max(0, Math.sin(t * w1 + ph)), 3) + 0.22 * Math.sin(t * w2)),
      0,
      1,
    );
  }
  // one reel step. F: {id, tn tension 0-1, pg progress 0-1, rt fight time, k pull scale}. Holding fire reels in and strains the
  // line; letting go eases the strain while the creature takes back a little line. Returns 1 landed, -1 snapped, 0 still fighting.
  function fishReel(F, held, dt, rig) {
    const p = fishPull(F.id, F.rt) * (F.k || 1);
    F.rt += dt;
    F.p = p;
    if (held) {
      F.tn += dt * (0.05 + 1.2 * Math.pow(p, 1.5)) * rig.tens;
      F.pg += dt * rig.reel * (1 - 0.55 * p);
    } else {
      F.tn = Math.max(0, F.tn - dt * 0.8);
      F.pg = Math.max(0, F.pg - dt * 0.08 * p);
    }
    return F.tn >= 1 ? -1 : F.pg >= 1 ? 1 : 0;
  }
  // a pilot above a creature's level fights it a little more easily (up to 25% less pull)
  const fishEase = (k, lvl) => 1 - Math.min(0.25, Math.max(0, lvl - (FISH[k] ? FISH[k].l : lvl)) * 0.01);
  // Gas volumes are deterministic world data, shared by rendering, fishing and future scoops.
  function genGasClouds(name) {
    const cfg = SECTORS[name];
    if (!cfg || name === 'hub' || cfg.gravityLab || cfg.privateGarden) return [];
    const R = rng(cfg.seed ^ 0x6a5c10),
      clouds = [],
      gate = new T.Vector3(...cfg.gates[0].p);
    for (let i = 0; i < 16; i++) {
      const r = 220 + R() * 100,
        c =
          i === 0
            ? gate
                .clone()
                .multiplyScalar(0.7)
                .add(new T.Vector3(240, 240, 0))
            : new T.Vector3(R() * 2 - 1, (R() * 2 - 1) * 0.45, R() * 2 - 1)
                .normalize()
                .multiplyScalar(cfg.size * (0.2 + R() * 0.57));
      clouds.push({ id: i, c, r, kind: 'gas' });
    }
    return clouds;
  }
  function gasAt(clouds, p) {
    return (clouds || []).find(c => p.distanceToSquared(c.c) < c.r * c.r) || null;
  }
  // A Peachskip's dust crosses the mouth of a real, open voxel ledge. The route
  // back under the ledge is wide enough for the fish even before any rock is mined.
  function peachHabitats(field, gate) {
    const sites = [];
    for (const rock of [...field].sort((a, b) => a.c.distanceToSquared(gate) - b.c.distanceToSquared(gate))) {
      if (rock.r < 12 || sites.some(site => rock.c.distanceToSquared(new T.Vector3(...site.pocket)) < 150 * 150))
        continue;
      for (let i = 0; i < rock.n; i++) {
        // Following a released fish pays off for miners: its roof is an exposed seam.
        if (rock.vox[i * 4 + 3] === 0) continue;
        const x = rock.vox[i * 4],
          y = rock.vox[i * 4 + 1],
          z = rock.vox[i * 4 + 2];
        if (rock.idx.has(vkey(x, y - 1, z)) || rock.idx.has(vkey(x, y - 2, z))) continue;
        // Reject thin tips: the roof must also cover the recess beside the fish.
        const dx = Math.abs(x) >= Math.abs(z) ? Math.sign(x) || 1 : 0,
          dz = dx ? 0 : Math.sign(z) || 1;
        if (!rock.idx.has(vkey(x - dx, y, z - dz))) continue;
        const pocket = new T.Vector3(x, y - 2.4, z).multiplyScalar(AST_V).add(rock.c);
        const outward = new T.Vector3(dx, 0, dz),
          side = new T.Vector3(-dz, 0, dx);
        const aim = pocket.clone().addScaledVector(outward, 12),
          puff = aim.clone().addScaledVector(side, -6);
        const entrance = aim.clone().addScaledVector(outward, 14);
        if (
          fishLineBlocked(pocket, entrance, [rock], null, [], null, 1.65) ||
          fishLineBlocked(puff, aim, [rock], null, [], null, 1.65)
        )
          continue;
        sites.push({ rock: rock.id, support: i, puff: puff.toArray(), aim: aim.toArray(), pocket: pocket.toArray() });
        break;
      }
      if (sites.length >= 12) break;
    }
    return sites;
  }

  function peachCastSite(sites, anchor, dir, reach, rocks, mined, ships, owner) {
    for (const site of sites || []) {
      if (mined?.get(site.rock)?.has(site.support)) continue;
      const b = new T.Vector3(...site.aim),
        delta = b.clone().sub(owner?.pos || anchor),
        along = delta.dot(dir);
      if (
        along < 2 ||
        b.distanceToSquared(anchor) > reach * reach ||
        delta.addScaledVector(dir, -along).lengthSq() > 16
      )
        continue;
      if (!fishLineBlocked(anchor, b, rocks, mined, ships, owner, FISH_HOOK_RADIUS)) return { site, b };
    }
    return null;
  }
  const FISH_TOW_SPEED = 1,
    FISH_CAST_TIME = 1.3,
    FISH_HOOK_RADIUS = 1.6;
  // Sweep the whole hook, not just its endpoint. Voxel boxes are expanded by the
  // hook radius; ships use their existing collision spheres. Contacts slide without
  // damaging or moving the other body. The chain uses the same sweeps with its radius.
  // The station bounds contain open flight paths. Trace the surfaces used by ships for hook and chain contact.
  function fishHubSweep(start, end, body, radius) {
    const delta = end.clone().sub(start),
      length = delta.length(),
      point = start.clone();
    const clearance = normal =>
      (body.hubShape ? hubShapeD(point, body.hubShape, normal) : hubHaloD(point, normal) - HUB_HALO.tube) - radius;
    let travel = 0;
    while (true) {
      const gap = clearance();
      if (gap <= 1e-6) {
        const n = new T.Vector3();
        clearance(n);
        return { t: length ? travel / length : 0, n, depth: Math.max(0, -gap) };
      }
      if (travel === length || gap > length - travel) return null;
      travel = Math.min(length, travel + Math.max(gap, 0.1));
      point.copy(start).addScaledVector(delta, travel / length);
    }
  }
  function fishMove(
    from,
    to,
    rocks = [],
    mined = null,
    ships = [],
    owner = null,
    moving = false,
    radius = FISH_HOOK_RADIUS,
    onTravel,
  ) {
    const p = from.clone(),
      goal = to.clone(),
      skin = 0.002;
    let time = 0;
    for (let pass = 0; pass < 8; pass++) {
      const delta = goal.clone().sub(p);
      let best = null;
      const keep = h => {
        if (h && (!best || h.t < best.t)) best = h;
      };
      const box = (c, extents) => {
        const rel = p.clone().sub(c);
        let enter = 0,
          leave = 1,
          axis = null,
          sign = 0,
          inside = true,
          depth = Infinity,
          exitAxis = 'x',
          exitSign = 1;
        for (const k of ['x', 'y', 'z']) {
          const half = typeof extents === 'number' ? extents : extents[k];
          const gap = half - Math.abs(rel[k]);
          if (gap <= 0) inside = false;
          if (gap < depth) {
            depth = gap;
            exitAxis = k;
            exitSign = Math.sign(rel[k]) || 1;
          }
          if (Math.abs(delta[k]) < 1e-12) {
            if (Math.abs(rel[k]) >= half) return;
            continue;
          }
          let lo = (-half - rel[k]) / delta[k],
            hi = (half - rel[k]) / delta[k],
            sg = -1;
          if (lo > hi) {
            [lo, hi] = [hi, lo];
            sg = 1;
          }
          if (lo >= enter) {
            enter = lo;
            axis = k;
            sign = sg;
          }
          leave = Math.min(leave, hi);
          if (enter > leave) return;
        }
        if (inside) {
          const n = new T.Vector3();
          n[exitAxis] = exitSign;
          keep({ t: 0, n, depth });
          return;
        }
        if (axis && enter >= 0 && enter <= 1 && leave >= 0) {
          const n = new T.Vector3();
          n[axis] = sign;
          keep({ t: enter, n, depth: 0 });
        }
      };
      const sphere = (start, end, r) => {
        const travel = end.clone().sub(start),
          rel = p.clone().sub(start),
          v = delta.clone().sub(travel),
          c = rel.lengthSq() - r * r;
        if (c < 0) {
          const d = rel.length(),
            n = d > 1e-9 ? rel.divideScalar(d) : new T.Vector3(0, 1, 0);
          keep({ t: 0, n, depth: r - d, travel });
          return;
        }
        const a = v.lengthSq(),
          b = rel.dot(v),
          disc = b * b - a * c;
        if (a < 1e-12 || b >= 0 || disc < 0) return;
        const t = (-b - Math.sqrt(disc)) / a;
        if (t < 0 || t > 1) return;
        keep({ t, n: rel.addScaledVector(v, t).normalize(), depth: 0, travel });
      };
      for (const a of rocks || []) {
        if (!a.r) continue;
        const bound = a.r + radius + AST_V,
          segment = delta.lengthSq(),
          u = segment ? clamp(a.c.clone().sub(p).dot(delta) / segment, 0, 1) : 0;
        if (p.clone().addScaledVector(delta, u).distanceToSquared(a.c) > bound * bound) continue;
        if (a.hubShape || a.hubHalo) {
          keep(fishHubSweep(p, goal, a, radius));
          continue;
        }
        if (a.hubBox) {
          box(a.c, a.half.clone().addScalar(radius));
          continue;
        }
        if (!a.idx) {
          sphere(a.c, a.c, a.r + radius);
          continue;
        }
        const gone = goneOf(a, mined),
          half = AST_V * 0.5 + radius,
          minX = Math.min(p.x, goal.x) - half,
          maxX = Math.max(p.x, goal.x) + half,
          minY = Math.min(p.y, goal.y) - half,
          maxY = Math.max(p.y, goal.y) + half,
          minZ = Math.min(p.z, goal.z) - half,
          maxZ = Math.max(p.z, goal.z) + half;
        const lo = [
            Math.ceil((minX - a.c.x) / AST_V),
            Math.ceil((minY - a.c.y) / AST_V),
            Math.ceil((minZ - a.c.z) / AST_V),
          ],
          hi = [
            Math.floor((maxX - a.c.x) / AST_V),
            Math.floor((maxY - a.c.y) / AST_V),
            Math.floor((maxZ - a.c.z) / AST_V),
          ];
        const cell = (i, x, y, z) => {
          if (i !== undefined && !(gone && gone.has(i)))
            box(new T.Vector3(x * AST_V + a.c.x, y * AST_V + a.c.y, z * AST_V + a.c.z), half);
        };
        if ((hi[0] - lo[0] + 1) * (hi[1] - lo[1] + 1) * (hi[2] - lo[2] + 1) < a.n) {
          for (let x = Math.max(-127, lo[0]); x <= Math.min(126, hi[0]); x++)
            for (let y = Math.max(-127, lo[1]); y <= Math.min(126, hi[1]); y++)
              for (let z = Math.max(-127, lo[2]); z <= Math.min(126, hi[2]); z++)
                cell(a.idx.get(vkey(x, y, z)), x, y, z);
        } else
          for (let i = 0; i < a.n; i++) {
            const x = a.vox[i * 4],
              y = a.vox[i * 4 + 1],
              z = a.vox[i * 4 + 2];
            if (x < lo[0] || x > hi[0] || y < lo[1] || y > hi[1] || z < lo[2] || z > hi[2]) continue;
            cell(i, x, y, z);
          }
      }
      for (const s of ships || []) {
        if (s === owner || !s.alive || s.decoy || !(s.r > 0)) continue;
        const start = moving && s.pp ? s.pp.clone().lerp(s.pos, time) : s.pos;
        sphere(start, s.pos, s.r + radius);
      }
      if (!best) {
        if (onTravel) onTravel(p, goal);
        return goal;
      }
      if (onTravel) onTravel(p, p.clone().addScaledVector(delta, best.t));
      p.addScaledVector(delta, best.t).addScaledVector(best.n, best.depth + skin);
      const rest = delta.multiplyScalar(1 - best.t),
        travel = best.travel ? best.travel.clone().multiplyScalar(1 - best.t) : new T.Vector3();
      const into = rest.clone().sub(travel).dot(best.n);
      if (into < 0) rest.addScaledVector(best.n, -into);
      goal.copy(p).add(rest);
      time += (1 - time) * best.t;
    }
    return p;
  }
  // A persistent, server-owned polyline represents the chain. Bends cannot take a
  // shortcut through a solid; mining, reversing and moving colliders can release them.
  const FISH_CHAIN_RADIUS = 0.4,
    FISH_ROPE_MAX = 96;
  // Server CPU cap for new chain detours. The server calls fishRopeTick(ms) at the start of each tick. Once that much time has
  // passed, a line that needs a new detour keeps its last path (with its ends moved to the ship and hook), is marked ropeStale,
  // and tries again next tick. A line that has waited longer than `starve` seconds routes anyway, so nobody waits for ever.
  // No cap unless fishRopeTick is called with ms > 0 (the client never calls it).
  const ropeClock = () => (typeof performance !== 'undefined' && performance.now ? performance.now() : Date.now());
  const ropeCap = { until: Infinity, starve: 0.5, deferred: 0, routed: 0, forced: 0 };
  function fishRopeTick(ms, starve) {
    ropeCap.until = ms > 0 && Number.isFinite(ms) ? ropeClock() + ms : Infinity;
    if (starve > 0) ropeCap.starve = starve;
  }
  function fishRopeStats(reset) {
    const r = { deferred: ropeCap.deferred, routed: ropeCap.routed, forced: ropeCap.forced };
    if (reset) ropeCap.deferred = ropeCap.routed = ropeCap.forced = 0;
    return r;
  }
  function fishRopeKeep(F, start, end, budget) {
    const pts = F.rope?.length > 1 ? F.rope.map(p => p.clone()) : [start.clone(), end.clone()];
    pts[0] = start.clone();
    pts[pts.length - 1] = end.clone();
    F.ropeStale = true;
    F.rope = pts;
    F.ropeLength = fishRopeLength(pts);
    F.ropeBlocked = F.ropeLength > budget;
    return F.ropeBlocked ? null : pts;
  }
  function winchOffset(hull, mount) {
    const h = HULLS[hull] || HULLS.fighter;
    const side = mount?.winch === 'port' ? -1 : mount?.winch === 'starboard' ? 1 : 0;
    return side * h.r * h.size * 0.58;
  }
  function fishAnchor(s, pos = s.pos, q = s.q) {
    const h = HULLS[s.lo?.hull] || HULLS.fighter,
      depth = GEAR_SKIN_DEPTH[s.lo?.skin];
    return new T.Vector3(
      winchOffset(s.lo?.hull, s.mount),
      -(depth === undefined ? GEAR_DEPTH[s.lo?.hull] || 1.05 : depth * h.r) * h.size - 0.24,
      0.3,
    )
      .applyQuaternion(q || new T.Quaternion())
      .add(pos);
  }
  function fishRopeLength(points) {
    let n = 0;
    for (let i = 1; i < points.length; i++) n += points[i - 1].distanceTo(points[i]);
    return n;
  }
  function fishRopePoint(points, d) {
    for (let i = 1; i < points.length; i++) {
      const n = points[i - 1].distanceTo(points[i]);
      if (d <= n) return points[i - 1].clone().lerp(points[i], n ? d / n : 0);
      d -= n;
    }
    return points[points.length - 1].clone();
  }
  function fishRopePack(F) {
    return (F.rope || []).map(p => p.toArray().map(n => +n.toFixed(4)));
  }
  // Exact segment tests against expanded voxel boxes and the existing ship spheres.
  function fishLineBlocked(a, b, rocks = [], mined = null, ships = [], owner = null, radius = FISH_CHAIN_RADIUS) {
    const d = b.clone().sub(a),
      len = d.lengthSq();
    const sphere = (c, r) => {
      const u = len ? clamp(c.clone().sub(a).dot(d) / len, 0, 1) : 0;
      return a.clone().addScaledVector(d, u).distanceToSquared(c) < r * r - 1e-8;
    };
    const box = (x, y, z, extents) => {
      let lo = 0,
        hi = 1;
      for (const [k, c] of [
        ['x', x],
        ['y', y],
        ['z', z],
      ]) {
        const h = typeof extents === 'number' ? extents : extents[k];
        if (Math.abs(d[k]) < 1e-12) {
          if (Math.abs(a[k] - c) >= h - 1e-8) return false;
          continue;
        }
        let u = (c - h - a[k]) / d[k],
          v = (c + h - a[k]) / d[k];
        if (u > v) [u, v] = [v, u];
        lo = Math.max(lo, u);
        hi = Math.min(hi, v);
        if (lo >= hi - 1e-9) return false;
      }
      return hi > 1e-8 && lo < 1 - 1e-8;
    };
    for (const r of rocks || []) {
      if (!r.r || !sphere(r.c, r.r + radius + AST_V)) continue;
      if (r.hubShape || r.hubHalo) {
        if (fishHubSweep(a, b, r, radius)) return true;
        continue;
      }
      if (r.hubBox) {
        if (box(r.c.x, r.c.y, r.c.z, r.half.clone().addScalar(radius))) return true;
        continue;
      }
      if (!r.idx) {
        if (sphere(r.c, r.r + radius)) return true;
        continue;
      }
      const gone = goneOf(r, mined),
        h = AST_V / 2 + radius,
        mins = ['x', 'y', 'z'].map(k => Math.ceil((Math.min(a[k], b[k]) - r.c[k] - h) / AST_V)),
        maxs = ['x', 'y', 'z'].map(k => Math.floor((Math.max(a[k], b[k]) - r.c[k] + h) / AST_V));
      const hit = (i, x, y, z) =>
        i !== undefined && !(gone && gone.has(i)) && box(r.c.x + x * AST_V, r.c.y + y * AST_V, r.c.z + z * AST_V, h);
      if ((maxs[0] - mins[0] + 1) * (maxs[1] - mins[1] + 1) * (maxs[2] - mins[2] + 1) < r.n) {
        for (let x = Math.max(-127, mins[0]); x <= Math.min(126, maxs[0]); x++)
          for (let y = Math.max(-127, mins[1]); y <= Math.min(126, maxs[1]); y++)
            for (let z = Math.max(-127, mins[2]); z <= Math.min(126, maxs[2]); z++)
              if (hit(r.idx.get(vkey(x, y, z)), x, y, z)) return true;
      } else for (let i = 0; i < r.n; i++) if (hit(i, r.vox[i * 4], r.vox[i * 4 + 1], r.vox[i * 4 + 2])) return true;
    }
    return (ships || []).some(s => s !== owner && s.alive && !s.decoy && s.r > 0 && sphere(s.pos, s.r + radius));
  }
  // Route new contacts on a voxel-sized grid, then pull the path taut with exact
  // visibility tests. Only obstructed spans search; ordinary towing is the fast path.
  // The bounded search fails closed: a trapped/overextended chain snaps, never clips.
  function fishRopeDetour(a, b, rocks, mined, ships, owner, budget) {
    const step = AST_V,
      margin = FISH_CHAIN_RADIUS + 0.02,
      heap = [],
      seen = new Map();
    let serial = 0;
    // Every point on a route within budget lies inside this prolate ellipsoid.
    // Cull bodies outside it once, rather than revisiting the whole sector per node.
    rocks = (rocks || []).filter(r => r.c.distanceTo(a) + r.c.distanceTo(b) <= budget + 2 * (r.r + AST_V + margin));
    ships = (ships || []).filter(
      s =>
        s !== owner && s.alive && !s.decoy && s.pos.distanceTo(a) + s.pos.distanceTo(b) <= budget + 2 * (s.r + margin),
    );
    const less = (a, b) => a.f < b.f || (a.f === b.f && a.order < b.order);
    const push = n => {
      heap.push(n);
      let i = heap.length - 1;
      while (i) {
        const p = (i - 1) >> 1;
        if (!less(n, heap[p])) break;
        heap[i] = heap[p];
        i = p;
      }
      heap[i] = n;
    };
    const pop = () => {
      const n = heap[0],
        last = heap.pop();
      if (heap.length) {
        let i = 0;
        while (i * 2 + 1 < heap.length) {
          let j = i * 2 + 1;
          if (j + 1 < heap.length && less(heap[j + 1], heap[j])) j++;
          if (!less(heap[j], last)) break;
          heap[i] = heap[j];
          i = j;
        }
        heap[i] = last;
      }
      return n;
    };
    const clear = (p, q, r = margin) => !fishLineBlocked(p, q, rocks, mined, ships, owner, r);
    const first = { x: 0, y: 0, z: 0, p: a.clone(), g: 0, f: a.distanceTo(b), order: serial++, prev: null };
    push(first);
    seen.set('0,0,0', first);
    for (let visits = 0; heap.length && visits < 12000; visits++) {
      const n = pop();
      if (n.closed) continue;
      n.closed = true;
      if (
        (visits % 6 === 0 || n.p.distanceTo(b) < step * 2) &&
        n.g + n.p.distanceTo(b) <= budget &&
        clear(n.p, b, FISH_CHAIN_RADIUS + 0.02)
      ) {
        const raw = [b.clone()];
        for (let p = n; p; p = p.prev) raw.push(p.p.clone());
        raw.reverse();
        const out = [raw[0]];
        for (let i = 0; i < raw.length - 1;) {
          let j = raw.length - 1;
          while (j > i + 1 && !clear(raw[i], raw[j], FISH_CHAIN_RADIUS + 0.02)) j--;
          out.push(raw[j]);
          i = j;
        }
        return out;
      }
      for (const [dx, dy, dz] of [
        [1, 0, 0],
        [-1, 0, 0],
        [0, 1, 0],
        [0, -1, 0],
        [0, 0, 1],
        [0, 0, -1],
      ]) {
        const x = n.x + dx,
          y = n.y + dy,
          z = n.z + dz,
          key = x + ',' + y + ',' + z,
          g = n.g + step,
          old = seen.get(key);
        if (old && old.g <= g) continue;
        const p = new T.Vector3(a.x + x * step, a.y + y * step, a.z + z * step),
          h = p.distanceTo(b);
        if (g + h > budget || !clear(n.p, p)) continue;
        const next = { x, y, z, p, g, f: g + h * 1.45, order: serial++, prev: n };
        seen.set(key, next);
        push(next);
      }
    }
    return null;
  }
  function fishRope(F, start, end, rocks = [], mined = null, ships = [], owner = null, budget = 300, moving = false) {
    const clear = (a, b) => !fishLineBlocked(a, b, rocks, mined, ships, owner);
    let points = F.rope?.length > 1 ? F.rope.map(p => p.clone()) : [start.clone(), end.clone()];
    // Sweep the span as its ends move, and sample moving ships between sparse bends.
    // This retains the side of contact even if an object crosses the line in one tick.
    const shipSweep =
      moving &&
      (ships || []).some(s => s !== owner && s.alive && !s.decoy && s.pp && s.pp.distanceToSquared(s.pos) > 1e-8);
    if (
      shipSweep ||
      points[0].distanceToSquared(start) > 1e-8 ||
      points[points.length - 1].distanceToSquared(end) > 1e-8
    ) {
      const swept = [start.clone()];
      for (let i = 1; i < points.length; i++) {
        const a = points[i - 1],
          b = points[i],
          na = i === 1 ? start : a,
          nb = i === points.length - 1 ? end : b,
          count = Math.max(1, Math.ceil(a.distanceTo(b) / 2));
        for (let j = 1; j <= count; j++) {
          const p = a.clone().lerp(b, j / count),
            want = na.clone().lerp(nb, j / count),
            q = fishMove(p, want, rocks, mined, ships, owner, shipSweep, FISH_CHAIN_RADIUS + 0.02);
          if (j === count || q.distanceToSquared(want) > 1e-6) swept.push(q);
        }
      }
      points = swept;
    }
    points[0] = start.clone();
    points[points.length - 1] = end.clone();
    // Relax bends by collision-safe movement, preserving the side of each obstacle.
    for (let i = 1; i < points.length - 1; i++) {
      const mid = points[i - 1]
          .clone()
          .add(points[i + 1])
          .multiplyScalar(0.5),
        p = fishMove(points[i], mid, rocks, mined, ships, owner, false, FISH_CHAIN_RADIUS + 0.02);
      if (clear(points[i - 1], p) && clear(p, points[i + 1])) points[i] = p;
      if (p.distanceTo(mid) < 0.01 && clear(points[i - 1], points[i + 1])) {
        points.splice(i, 1);
        i--;
      }
    }
    for (let i = 1; i < points.length; i++)
      if (!clear(points[i - 1], points[i])) {
        const now = ropeClock();
        if (now > ropeCap.until) {
          if (!F.ropeWait) F.ropeWait = now;
          if (now - F.ropeWait < ropeCap.starve * 1000) {
            ropeCap.deferred++;
            return fishRopeKeep(F, start, end, budget);
          }
          ropeCap.forced++;
        }
        ropeCap.routed++;
        const route = fishRopeDetour(points[i - 1], points[i], rocks, mined, ships, owner, budget);
        if (!route) {
          F.ropeBlocked = true;
          return null;
        }
        points.splice(i - 1, 2, ...route);
        i += route.length - 2;
        if (points.length > FISH_ROPE_MAX) {
          F.ropeBlocked = true;
          return null;
        }
      }
    if (points.length > FISH_ROPE_MAX) {
      F.ropeBlocked = true;
      return null;
    }
    F.ropeWait = 0;
    F.ropeStale = false;
    F.rope = points;
    F.ropeLength = fishRopeLength(points);
    F.ropeBlocked = F.ropeLength > budget;
    return F.ropeBlocked ? null : points;
  }
  // A loose hook stays put until its paid-out line is taut, then follows its wrapped path.
  // Only actual hook motion inside gas counts as fishing time (casting and idle lines do not).
  function fishTow(F, pos, range, dt, clouds, rocks = [], mined = null, ships = [], owner = null, onHookTravel) {
    const old = F.b.clone(),
      budget = range * FISH_SNAP;
    F.b.copy(fishMove(old, F.b, rocks, mined, ships, owner, true, FISH_HOOK_RADIUS, onHookTravel));
    if (!fishRope(F, pos, F.b, rocks, mined, ships, owner, budget, true)) return 0;
    const length =
      F.ph === 'retrieve'
        ? Math.max(2, (F.length ?? range * 0.6) - dt * 100)
        : F.ph === 'reel'
          ? (F.reelLength || range * 0.6) * (1 - clamp(F.pg || 0, 0, 1) * 0.92)
          : range * 0.6;
    if (F.ph === 'retrieve') F.length = length;
    // Follow each bend in order. Sweeping directly toward the ship would cut corners.
    let pull = Math.max(0, F.ropeLength - length);
    for (let i = F.rope.length - 2; i >= 0 && pull > 0.001; i--) {
      const target = F.rope[i],
        dist = F.b.distanceTo(target),
        want = F.b.clone().lerp(target, Math.min(1, pull / Math.max(0.001, dist))),
        next = fishMove(F.b, want, rocks, mined, ships, owner, false, FISH_HOOK_RADIUS, onHookTravel);
      const moved = F.b.distanceTo(next);
      F.b.copy(next);
      pull -= moved;
      if (next.distanceTo(want) > 0.01) break;
    }
    if (!fishRope(F, pos, F.b, rocks, mined, ships, owner, budget)) return 0;
    F.snagged = F.ropeLength > length + 0.1;
    F.gas = !!gasAt(clouds, F.b);
    F.drag = dt > 0 && old.distanceTo(F.b) >= FISH_TOW_SPEED * dt;
    return F.gas && F.drag ? dt : 0;
  }
  const BAIT_CAP = 50;
  const BAITS = {
    prismBait: {
      name: 'Prism lure',
      cost: { lumen: 3, circuitry: 1 },
      effect: 'Favors rarer catches within your Fishing level.',
    },
    softBait: {
      name: 'Soft-grip bait',
      cost: { ferrite: 3, scrap: 1 },
      effect: 'Widens the hook window by 0.4 s and cuts reeling strain by 30%.',
    },
    peachBait: {
      name: 'Peachskip lure',
      cost: { pearlPigment: 1, lumen: 3 },
      effect: 'In Haven, one in four hooks attracts a Peachskip once you meet its Fishing level.',
    },
    flashBait: {
      name: 'Flash bait',
      cost: { pyrene: 2, ferrite: 2 },
      effect: 'Cuts the wait for a bite by 60% while towing in gas.',
    },
  };
  for (const [key, bait] of Object.entries(BAITS)) {
    CRAFT[key] = {
      name: bait.name,
      cost: bait.cost,
      eng: 1,
      xp: 5,
      part: true,
      category: 'bait',
      yield: 10,
      blurb: 'Makes 10 pieces. ' + bait.effect,
    };
  }
  function baitedRig(rig, type) {
    if (!rig || !Object.hasOwn(BAITS, type)) return rig;
    if (type === 'prismBait') return { ...rig, luck: rig.luck + 0.16 };
    if (type === 'softBait') return { ...rig, hook: rig.hook + 0.4, tens: rig.tens * 0.7 };
    if (type === 'flashBait') return { ...rig, waitScale: 0.4 };
    return rig;
  }
  function baitedCatch(sector, level, luck, bait, random = Math.random) {
    const target = FISH.haven_peachskip;
    if (bait === 'peachBait' && sector === target.s && level >= target.l && random() < 0.25) return 'haven_peachskip';
    return fishRoll(sector, level, luck, random);
  }
  Object.assign(NAMES2, {
    mineralPigment: 'Mineral pigment',
    pearlPigment: 'Pearl concentrate',
    hunterGlow: 'Hunter Amber engine kit',
    wreckLead: 'Drift wreck coordinates',
  });
  for (const [key, item] of Object.entries(FINISHES)) NAMES2[key] = item.name;
  for (const [key, names] of Object.entries(PAINT_CASES)) NAMES2[key] = 'Unidentified paint · ' + names[0];
  CRAFT.pearlCase3 = {
    name: 'Haven Pearl',
    part: true,
    category: 'finishes',
    eng: 1,
    xp: 20,
    cost: { mineralPigment: 2, pearlPigment: 2, lens: 1 },
    blurb: 'Blend mineral pigment and pearl concentrate into a tradable Rare hull and trim finish.',
  };
  for (const plant of Object.values(BIO_SEEDS)) {
    NAMES2[plant.id] = plant.name;
    NAMES2[plant.crop] = plant.cropName;
    VALUE[plant.id] = Math.round(plant.price / 2);
    VALUE[plant.crop] = plant.price;
    FLAVOR[plant.id] = { f: plant.zone, x: `Search wrecks and asteroid cores. Plant at Botany level ${plant.reqLv}.` };
    FLAVOR[plant.crop] = { f: plant.cropName, x: `${plant.trait} Hub buyer: ${plant.price} cr each.` };
  }
  const TRADE_EXTRAS = [
    ...Object.keys(PAINT_CASES),
    ...Object.keys(FINISHES),
    'mineralPigment',
    'pearlPigment',
    'hunterGlow',
    'wreckLead',
    ...Object.values(BIO_SEEDS).flatMap(plant => [plant.id, plant.crop]),
    'bio_compost',
    'gas_h2o',
    'gas_nitrogen',
    'gas_ion',
    'gas_velvet',
    'gas_amber',
    'gas_slag',
    'gas_aether',
    'gas_void',
    'food_solara_skewer',
    'food_miners_feast',
    'food_pepper_seared',
    'food_cryo_broth',
    'food_solar_elixir',
    'food_orchid_tea',
    'food_void_banquet',
    'cons_hull_patch',
    'cons_shield_cell',
    'cons_thermal_purge',
    'cons_overdrive_cell',
  ];
  // Refine higher-tier Workshop recipes (Mk III–V) so they make direct, achievable use of the
  // new zone ores (Aetherium Alloy, Solarium Matrix, Voidstone Core) and high-zone enemy drops
  // (Flux Coil, Solar Capacitor, Void Singularity Core) without excessive base-plate bloat.
  for (const it of Object.values(CRAFT)) {
    if (!it || !it.cost || !it.slot || it.part) continue;
    if (it.tier === 3) {
      if (it.cost.plate > 30) it.cost.plate = 24;
      it.cost.aetherIngot = 3;
      it.cost.fluxCore = 2;
    } else if (it.tier === 4) {
      if (it.cost.plate > 45) it.cost.plate = 36;
      it.cost.solarBar = 4;
      it.cost.plasmaCell = 2;
    } else if (it.tier >= 5) {
      if (it.cost.plate > 60) it.cost.plate = 48;
      it.cost.voidPrism = 5;
      it.cost.voidHeart = 2;
    }
  }
  // Upgraded rigs use renewable catch pigment, never an identified finish or a trophy.
  // Return the actual source of each input, including multi-step refinery paths.
  const MATERIAL_ORIGIN = {
    ferrite: 'Haven · Mining 1 or Dockbot',
    lumen: 'Haven / Solara Belt · Mining 10',
    pyrene: 'Mining 20',
    qubite: 'Mining 35',
    aetherium: 'Velvet Abyss / Drift · Mining 15',
    solarium: 'Foundry / Shattered Reach · Mining 25',
    voidstone: 'Black Rim · Mining 40',
    scrap: 'Wreck salvage or Dockbot',
    circuitry: 'Wreck salvage or Dockbot',
    core: 'Wreck salvage · elites',
    fluxCore: 'Velvet Abyss / Drift wrecks',
    plasmaCell: 'Foundry / Shattered Reach wrecks',
    voidHeart: 'Black Rim hostiles',
    hcore: 'Hunter wreck · Salvage 55',
    prism: 'Qubite or Voidstone · Mining 55 in contested space',
    mineralPigment: 'Mining bonus',
    pearlPigment: 'Fishing bonus · keep the catch',
    gas_h2o: 'Haven / Solara Belt · skim',
    gas_ion: 'Haven / Solara Belt · skim',
    gas_nitrogen: 'Haven / Solara Belt · skim',
    gas_velvet: 'Velvet Abyss · skim',
    gas_amber: 'The Drift · skim',
    gas_slag: 'The Foundry · skim',
    gas_aether: 'Shattered Reach · skim',
    gas_void: 'Black Rim / Crucible · skim',
    lattice: 'Workshop · Components · Engineering 35',
  };
  for (const [id, r] of Object.entries(REFINE))
    MATERIAL_ORIGIN[id] = `Refine ${r.n} ${NAMES2[r.from]} · ${MATERIAL_ORIGIN[r.from]}`;
  const FIT_SLOTS = ['tool', 'util', 'mod', 'gun1', 'gun2'],
    fitsSlot = (it, sl) => !!it && (it.slot === sl || (it.slot === 'gun' && (sl === 'gun1' || sl === 'gun2'))),
    VAULT_KEYS = [...new Set(RAW.concat(LEGEND, Object.keys(REFINE), Object.keys(CRAFT), FISH_KEYS, TRADE_EXTRAS))];
  function marketCategory(item) {
    if (FINISHES[item] || PAINT_CASES[item] || ['hunterGlow', 'mineralPigment', 'pearlPigment'].includes(item))
      return 'Cosmetics';
    if (BAITS[item] || FISH[item]) return 'Fishing';
    if (
      item === 'bio_compost' ||
      item.startsWith('seed_') ||
      item.startsWith('crop_') ||
      item.startsWith('gas_') ||
      item.startsWith('food_') ||
      item.startsWith('cons_')
    )
      return 'Bio & Cooking';
    if (CRAFT[item]?.slot) return 'Equipment';
    return item === 'wreckLead' ? 'Salvage' : 'Materials';
  }
  // Credits are whole units. Carry rounding across fills on the same buy order.
  const marketTax = (gross, priorGross = 0) => Math.ceil((priorGross + gross) / 20) - Math.ceil(priorGross / 20);
  function fitBonus(fit, mount) {
    const f = fit || {},
      b = { mine: MINE_T, cargo: 1, hp: 1, dmg: 1, sh: 1, g1: 1, g2: 1 };
    for (const sl of FIT_SLOTS) {
      const it = CRAFT[f[sl]];
      if (!fitsSlot(it, sl) || !it.fx) continue;
      if (it.slot === 'gun') b[sl === 'gun1' ? 'g1' : 'g2'] = it.fx.wdmg;
      else Object.assign(b, it.fx);
    }
    if (mount?.hold === 'racks' && CRAFT[f.mod]?.fam === 'sboost') b.sh *= 1.1;
    return b;
  }
  // sector loadout: a fitted crafted gun replaces that gun
  function fitLo(lo, fit) {
    const f = fit || {},
      o = Object.assign({}, lo);
    if (fitsSlot(CRAFT[f.gun1], 'gun1')) o.wep = CRAFT[f.gun1].wep;
    if (fitsSlot(CRAFT[f.gun2], 'gun2')) o.wep2 = CRAFT[f.gun2].wep;
    return o;
  }
  const carryValue = o => {
    let v = 0;
    for (const k in o || {}) v += (VALUE[k] || 0) * o[k];
    return v;
  };
  // sectors: the Hub (safe, no rocks, the station: the only place to unload, refine, craft and change ship) has three gates,
  // to Haven (safe mining), the Drift (pirates) and Black Rim (open PvP, hunters, Qubite). Each of those has one gate back to the Hub.
  // size: radius of the flyable space (a ranked arena is 1000 m). pve: guns are live. pvp: pilots can shoot each other,
  // and the entire cargo hold drops on death. spool: seconds to jump out (any hit restarts it). wreckT: wreck lifetime.
  // qub: share of ore seams that are Qubite. cl/clf: number of rock clusters and the share of rocks in them.
  // The same solid station pieces drive rendering and collision on both peers.
  // The rotating spindle is axisymmetric in physics; the parking ring stays still.
  // Undamaged hull belly depths in model space; cosmetic depths are fractions of hull radius.
  const GEAR_DEPTH = {
    interceptor: 0.84,
    fighter: 1.05,
    frigate: 1.05,
    recon: 0.42,
    mirage: 0.21,
    engineer: 1.05,
    lancer: 0.63,
    harpoon: 0.63,
    aegis: 1.47,
    prism: 0.84,
    sapper: 1.26,
    breaker: 2.1,
    breacher: 1.05,
    anchor: 1.05,
    oracle: 0.63,
    furnace: 1.05,
  };
  const GEAR_SKIN_DEPTH = {
    frog: 0.345749185338823,
    bee: 0.3625019293031114,
    strawberry: 0.44538107239509667,
    carrot: 0.23934743828716037,
    eggplant: 0.28473762619870374,
    'pea-pod': 0.2729946284683507,
  };
  function landingHeight(lo) {
    const h = HULLS[lo.hull],
      depth = GEAR_SKIN_DEPTH[lo.skin];
    return ((depth === undefined ? GEAR_DEPTH[lo.hull] : depth * h.r) + h.r * 0.2) * h.size;
  }
  // Option 3 Hub: colossal 1040m hollow cube (thickened 190m walls) + 6 moving floating circular docking discs.
  const HUB_DOCK = { inner: 0, outer: 190, ceiling: 48, speed: 45 };
  const HUB_DISC_COUNT = 6;
  function hubClockSeconds() {
    // The orbit rates are not whole cycles per UTC day. Wrapping here teleports
    // the decks (and any docked ship) by kilometres at midnight.
    return Date.now() / 1000;
  }
  function hubDiscPos(i, t = hubClockSeconds()) {
    const angle = i * (Math.PI / 3) + t * 0.0065;
    const r = 1080 + 140 * Math.sin(t * 0.017 + i * 1.0471975512);
    const y = 140 * Math.sin(t * 0.015 + i * 2.0943951024);
    return { x: Math.sin(angle) * r, y, z: Math.cos(angle) * r, r: 190, inner: 0 };
  }
  function hubDiscVel(i, t = hubClockSeconds()) {
    const a = hubDiscPos(i, t),
      b = hubDiscPos(i, t + 0.05);
    return { x: (b.x - a.x) * 20, y: (b.y - a.y) * 20, z: (b.z - a.z) * 20 };
  }
  const HUB_DISCS = Array.from({ length: HUB_DISC_COUNT }, (_, i) => hubDiscPos(i, 0));
  const DOCK_UP_MIN = Math.cos(Math.PI / 4);
  // A ship's local up axis must point within 45 degrees of the deck normal.
  const dockAligned = q => 1 - 2 * (q.x * q.x + q.z * q.z) >= DOCK_UP_MIN;
  const HUB_PARTS = [
    // 4 X-aligned colossal hollow cube edge beams (1040 x 190 x 190, centers ±425)
    { p: [0, 425, 425], size: [1040, 190, 190], style: 'cube' },
    { p: [0, 425, -425], size: [1040, 190, 190], style: 'cube' },
    { p: [0, -425, 425], size: [1040, 190, 190], style: 'cube' },
    { p: [0, -425, -425], size: [1040, 190, 190], style: 'cube' },
    // 4 Y-aligned colossal hollow cube vertical columns (190 x 660 x 190)
    { p: [425, 0, 425], size: [190, 660, 190], style: 'cube' },
    { p: [425, 0, -425], size: [190, 660, 190], style: 'cube' },
    { p: [-425, 0, 425], size: [190, 660, 190], style: 'cube' },
    { p: [-425, 0, -425], size: [190, 660, 190], style: 'cube' },
    // 4 Z-aligned colossal hollow cube depth beams (190 x 190 x 660)
    { p: [425, 425, 0], size: [190, 190, 660], style: 'cube' },
    { p: [425, -425, 0], size: [190, 190, 660], style: 'cube' },
    { p: [-425, 425, 0], size: [190, 190, 660], style: 'cube' },
    { p: [-425, -425, 0], size: [190, 190, 660], style: 'cube' },
    // 6 floating docking disc decks (circular r=190m, flat landing top at d.y), central comms spires, and underside reactor pylons
    ...HUB_DISCS.flatMap(d => [
      { p: [d.x, d.y - 13, d.z], size: [380, 26, 380], style: 'disc' },
      { p: [d.x, d.y + 42, d.z], size: [36, 84, 36], style: 'spire' },
      { p: [d.x, d.y - 58, d.z], size: [120, 66, 120], style: 'pylon' },
    ]),
  ];
  const HUB_HALO = { p: [0, 550, 0], r: 330, tube: 6 };
  const hubBodies = () =>
    HUB_PARTS.map(b => ({
      hubBox: true,
      style: b.style,
      c: new T.Vector3(...b.p),
      half: new T.Vector3(...b.size).multiplyScalar(0.5),
      r: Math.hypot(...b.size) / 2,
    }));
  function syncHubDiscs(rocks, t = hubClockSeconds()) {
    if (!rocks) return;
    const baseIdx = rocks.findIndex(r => r && r.hubBox);
    if (baseIdx < 0 || rocks.length < baseIdx + 30) return;
    for (let i = 0; i < HUB_DISC_COUNT; i++) {
      const d = hubDiscPos(i, t);
      const deck = rocks[baseIdx + 12 + i * 3];
      const spire = rocks[baseIdx + 12 + i * 3 + 1];
      const pylon = rocks[baseIdx + 12 + i * 3 + 2];
      if (deck && deck.hubBox) deck.c.set(d.x, d.y - 13, d.z);
      if (spire && spire.hubBox) spire.c.set(d.x, d.y + 42, d.z);
      if (pylon && pylon.hubBox) pylon.c.set(d.x, d.y - 58, d.z);
    }
  }
  const hubDockInfo = (p, t = hubClockSeconds()) => {
    for (let i = 0; i < HUB_DISC_COUNT; i++) {
      const d = hubDiscPos(i, t);
      const r = Math.hypot(p.x - d.x, p.z - d.z);
      if (r >= d.inner && r <= d.r && p.y >= d.y - 4 && p.y < d.y + HUB_DOCK.ceiling) {
        const v = hubDiscVel(i, t);
        return { index: i, y: d.y, vx: v.x, vy: v.y, vz: v.z };
      }
    }
    return null;
  };
  const inHubDock = p => hubDockInfo(p) !== null;
  function hubHaloD(p, n) {
    const x = p.x,
      y = p.y - 550,
      z = p.z,
      rad = Math.hypot(x, z) || 1e-6,
      dr = rad - 330,
      d = Math.hypot(dr, y) || 1e-6;
    if (n) n.set(((x / rad) * dr) / d, y / d, ((z / rad) * dr) / d);
    return d;
  }
  // Signed distance to a revolved polygon, used by flight and projectile collision.
  function hubShapeD(p, kind, n) {
    const r = Math.hypot(p.x, p.z),
      v =
        kind === 'core'
          ? [
              [0, -500],
              [18, -500],
              [230, 250],
              [18, 1000],
              [0, 1000],
            ]
          : [
              [HUB_DOCK.inner, -24],
              [HUB_DOCK.outer, -24],
              [HUB_DOCK.outer, 0],
              [HUB_DOCK.inner, 0],
            ];
    let best = Infinity,
      nr = 0,
      ny = 1,
      inside = false;
    for (let i = 0, j = v.length - 1; i < v.length; j = i++) {
      const a = v[j],
        b = v[i],
        dx = b[0] - a[0],
        dy = b[1] - a[1],
        t = clamp(((r - a[0]) * dx + (p.y - a[1]) * dy) / (dx * dx + dy * dy), 0, 1),
        x = r - a[0] - t * dx,
        y = p.y - a[1] - t * dy,
        d = Math.hypot(x, y);
      if (d < best && !(kind === 'core' && a[0] === 0 && b[0] === 0)) {
        best = d;
        nr = x;
        ny = y;
      }
      if (a[1] > p.y !== b[1] > p.y && r < ((b[0] - a[0]) * (p.y - a[1])) / (b[1] - a[1]) + a[0]) inside = !inside;
    }
    if (kind === 'core') inside = p.y >= -500 && p.y <= 1000 && r < 230 - (Math.abs(p.y - 250) * 212) / 750;
    const sign = inside ? -1 : 1;
    if (n) {
      const len = Math.hypot(nr, ny) || 1;
      n.set(
        r ? (((sign * nr) / len) * p.x) / r : (sign * nr) / len,
        (sign * ny) / len,
        r ? (((sign * nr) / len) * p.z) / r : 0,
      );
    }
    return best * sign;
  }
  function hubBoxHit(p, q, a) {
    const start = q || p;
    if (a.style === 'disc' || a.style === 'pylon') {
      // Ship collision and the visible deck/pylon use vertical cylinders.
      // Ray and point queries must not hit their empty square corners.
      const dx = p.x - start.x,
        dy = p.y - start.y,
        dz = p.z - start.z,
        sx = start.x - a.c.x,
        sy = start.y - a.c.y,
        sz = start.z - a.c.z,
        r = a.half.x;
      let lo = 0,
        hi = 1;
      if (Math.abs(dy) < 1e-9) {
        if (Math.abs(sy) > a.half.y) return false;
      } else {
        let u = (-a.half.y - sy) / dy,
          v = (a.half.y - sy) / dy;
        if (u > v) [u, v] = [v, u];
        lo = Math.max(lo, u);
        hi = Math.min(hi, v);
        if (lo > hi) return false;
      }
      const A = dx * dx + dz * dz,
        B = 2 * (sx * dx + sz * dz),
        C = sx * sx + sz * sz - r * r;
      if (A < 1e-12) return C <= 0;
      const discriminant = B * B - 4 * A * C;
      if (discriminant < 0) return false;
      const root = Math.sqrt(discriminant);
      lo = Math.max(lo, (-B - root) / (2 * A));
      hi = Math.min(hi, (-B + root) / (2 * A));
      return lo <= hi;
    }
    let lo = 0,
      hi = 1;
    for (const k of ['x', 'y', 'z']) {
      const d = p[k] - start[k],
        n = a.c[k] - a.half[k],
        m = a.c[k] + a.half[k];
      if (Math.abs(d) < 1e-9) {
        if (start[k] < n || start[k] > m) return false;
      } else {
        let u = (n - start[k]) / d,
          v = (m - start[k]) / d;
        if (u > v) [u, v] = [v, u];
        lo = Math.max(lo, u);
        hi = Math.min(hi, v);
        if (lo > hi) return false;
      }
    }
    return true;
  }
  function hubBoxPush(s, a, bump) {
    if (a.style === 'disc' || a.style === 'pylon') {
      // Exact vertical cylinder collision (disc r = 190m, underside pylon r = 60m)
      if (a.style === 'disc' && s.park && s.gearDown) return;
      const dx = s.pos.x - a.c.x,
        dz = s.pos.z - a.c.z,
        cylR = a.half.x,
        horiz = Math.hypot(dx, dz);
      const clampedH = Math.min(horiz, cylR);
      const cx = horiz > 1e-6 ? a.c.x + (dx / horiz) * clampedH : a.c.x;
      const cz = horiz > 1e-6 ? a.c.z + (dz / horiz) * clampedH : a.c.z;
      const cy = clamp(s.pos.y, a.c.y - a.half.y, a.c.y + a.half.y);
      _n.set(s.pos.x - cx, s.pos.y - cy, s.pos.z - cz);
      const d = _n.length();
      if (d >= s.r) return;
      if (d > 1e-6) {
        _n.divideScalar(d);
        bump(_n, s.r - d);
        return;
      }
      const penY = a.half.y - Math.abs(s.pos.y - a.c.y);
      const penR = cylR - horiz;
      if (penY <= penR) {
        _n.set(0, s.pos.y >= a.c.y ? 1 : -1, 0);
        bump(_n, penY + s.r);
      } else {
        const inv = horiz > 1e-6 ? 1 / horiz : 1;
        _n.set(horiz > 1e-6 ? dx * inv : 1, 0, horiz > 1e-6 ? dz * inv : 0);
        bump(_n, penR + s.r);
      }
      return;
    }
    _n.copy(s.pos).clamp(_v.copy(a.c).sub(a.half), _d.copy(a.c).add(a.half));
    _n.subVectors(s.pos, _n);
    const d = _n.length();
    if (d >= s.r) return;
    if (d > 1e-6) {
      _n.divideScalar(d);
      const r = a.style === 'disc' && s.park && s.gearDown && _n.y > 0.99 ? Math.min(s.r, landingHeight(s.lo)) : s.r;
      if (d < r) bump(_n, r - d);
      return;
    }
    let axis = 'x',
      pen = Infinity;
    for (const k of ['x', 'y', 'z']) {
      const v = a.half[k] - Math.abs(s.pos[k] - a.c[k]);
      if (v < pen) {
        axis = k;
        pen = v;
      }
    }
    _n.set(0, 0, 0);
    _n[axis] = Math.sign(s.pos[axis] - a.c[axis]) || 1;
    bump(_n, pen + s.r);
  }
  const SECTORS = {
    hub: {
      name: 'The Hub',
      seed: 131071,
      n: 0,
      size: 3300,
      hulks: 2,
      rich: 0,
      pve: false,
      pvp: false,
      station: true,
      spool: 0,
      wreckT: 180,
      gates: [
        { p: [0, 180, -2450], to: 'quarry' },
        { p: [1915, 160, -1528], to: 'haven' },
        { p: [2388, 160, 545], to: 'abyss' },
        { p: [1063, 160, 2207], to: 'drift' },
        { p: [-1063, 160, 2207], to: 'foundry' },
        { p: [-2388, 160, 545], to: 'reach' },
        { p: [-1915, 160, -1528], to: 'rim' },
        { p: [0, -700, -2300], to: 'gravlab' },
        { p: [0, 220, 1860], to: 'greenhouse' },
      ],
    },
    greenhouse: {
      name: 'Greenhouse',
      privateGarden: true,
      seed: 67531,
      n: 0,
      size: 750,
      hulks: 0,
      rich: 0,
      pve: false,
      pvp: false,
      station: false,
      spool: 0,
      wreckT: 0,
      gates: [{ p: [0, 0, -360], to: 'hub' }],
    },
    gravlab: {
      name: 'Gravity Test Range',
      seed: 161216,
      n: 40,
      size: 2600,
      hulks: 1,
      rich: 1,
      gravity: true,
      gravityScale: 1,
      gravityLab: true,
      pve: true,
      pvp: false,
      station: false,
      spool: 0,
      wreckT: 600,
      gates: [{ p: [0, 80, -1800], to: 'hub' }],
    },
    haven: {
      name: 'Solara Belt',
      seed: 424242,
      n: 100,
      size: 2600,
      hulks: 2,
      rich: 0,
      pve: false,
      pvp: false,
      station: false,
      spool: 0,
      wreckT: 180,
      gates: [{ p: [0, 60, -1750], to: 'hub' }],
    },
    quarry: {
      name: 'Haven',
      seed: 619421,
      n: 120,
      size: 2700,
      hulks: 0,
      rich: 1.5,
      qub: 0.22,
      cl: 8,
      clf: 0.65,
      pve: false,
      pvp: false,
      station: false,
      spool: 0,
      wreckT: 180,
      gates: [{ p: [0, 80, -1800], to: 'hub' }],
    },
    abyss: {
      name: 'Velvet Abyss',
      seed: 518827,
      n: 85,
      size: 2800,
      hulks: 2,
      rich: 0.45,
      pve: true,
      pvp: false,
      station: false,
      spool: 2,
      wreckT: 180,
      gates: [
        { p: [0, 60, -1850], to: 'hub' },
        { p: [-1600, 60, -920], to: 'haven' },
        { p: [1600, 60, 920], to: 'drift' },
      ],
    },
    drift: {
      name: 'The Drift',
      seed: 977531,
      n: 110,
      size: 3000,
      hulks: 3,
      rich: 1,
      pve: true,
      pvp: false,
      station: false,
      spool: 3,
      wreckT: 180,
      gates: [{ p: [0, 60, 1900], to: 'hub' }],
    },
    foundry: {
      name: 'The Foundry',
      seed: 734919,
      n: 125,
      size: 3000,
      hulks: 3,
      rich: 1.35,
      qub: 0.14,
      cl: 8,
      clf: 0.65,
      pve: true,
      pvp: false,
      station: false,
      spool: 3,
      wreckT: 210,
      gates: [
        { p: [0, 60, 1950], to: 'hub' },
        { p: [1680, 60, -970], to: 'drift' },
        { p: [-1680, 60, -970], to: 'reach' },
      ],
    },
    reach: {
      name: 'Shattered Reach',
      seed: 842161,
      n: 115,
      size: 3100,
      hulks: 5,
      rich: 1.45,
      qub: 0.2,
      cl: 7,
      clf: 0.6,
      pve: true,
      pvp: false,
      station: false,
      spool: 3,
      wreckT: 240,
      gates: [
        { p: [0, 60, -2050], to: 'hub' },
        { p: [1750, 60, 1020], to: 'foundry' },
        { p: [-1750, 60, 1020], to: 'rim' },
      ],
    },
    rim: {
      name: 'Black Rim',
      seed: 660613,
      n: 130,
      size: 3000,
      hulks: 3,
      rich: 1.6,
      qub: 0.3,
      cl: 9,
      clf: 0.72,
      pve: true,
      pvp: false,
      station: false,
      spool: 3,
      wreckT: 300,
      gates: [{ p: [0, 60, 2300], to: 'hub' }],
    },
    crucible: {
      name: 'The Crucible',
      seed: 909091,
      n: 75,
      size: 2800,
      hulks: 4,
      rich: 1.2,
      pve: true,
      pvp: true,
      teamWarfront: true,
      station: false,
      spool: 3,
      wreckT: 180,
      gates: [{ p: [0, 60, -1850], to: 'hub' }],
      warfrontObjectives: {
        central_spire: { id: 'central_spire', name: 'Central Spire', type: 'grand_keep', pos: [0, 40, 0], radius: 170 },
        north_bastion: { id: 'north_bastion', name: 'North Bastion', type: 'keep', pos: [0, 20, -680], radius: 140 },
        south_citadel: { id: 'south_citadel', name: 'South Citadel', type: 'keep', pos: [0, 20, 680], radius: 140 },
        alpha_refinery: {
          id: 'alpha_refinery',
          name: 'Alpha Refinery',
          type: 'supply_depot',
          pos: [-620, -10, 0],
          radius: 110,
        },
        beta_relay: { id: 'beta_relay', name: 'Beta Relay', type: 'supply_depot', pos: [620, -10, 0], radius: 110 },
      },
      lighting: {
        fog: '1a0918',
        sun: 'ff4d8d',
        sunIntensity: 1.35,
        ambient: '142c44',
        sky: 'crimson-cyan-synthwave',
        gasColor: '#ff3b9a',
        accentColor: '#3cf0ff',
      },
    },
    strike: {
      name: 'Strike Arena',
      seed: 717173,
      n: 28,
      size: 2000,
      hulks: 2,
      rich: 1.0,
      pve: true,
      pvp: false,
      safe: true,
      instancedArena: true,
      station: false,
      spool: 3,
      wreckT: 180,
      gates: [{ p: [0, 60, -1650], to: 'hub' }],
      lighting: {
        fog: '0b1024',
        sun: '5cc8ff',
        sunIntensity: 1.35,
        ambient: '1a1438',
        sky: 'eclipse-violet-cyan',
        gasColor: '#6f42ff',
        accentColor: '#3cf0ff',
      },
    },
  };
  // Orbit v1. The wire advertises only the durable UTC epoch and server clock;
  // native World mirrors this rule (cross-checked by the orbit parity suite).
  const GREENHOUSE_R = 1860,
    GREENHOUSE_PERIOD_MS = 1800000,
    GREENHOUSE_Y = 220;
  const ORBIT_MAX_MS = 8640000000000000;
  function greenhouseOrbit(epoch, now, out) {
    const elapsed =
      Number.isSafeInteger(epoch) && epoch > 0 && epoch <= ORBIT_MAX_MS && Number.isFinite(now) && now <= ORBIT_MAX_MS
        ? Math.max(0, now - epoch)
        : 0;
    // Lift away from the through-traffic altitude before a full sweep. Ramp
    // angular speed up from zero over 20 s. No change to the original gate at t=0.
    const run = elapsed < 20000 ? (elapsed * elapsed) / 40000 : elapsed - 10000;
    const a = ((run % GREENHOUSE_PERIOD_MS) / GREENHOUSE_PERIOD_MS) * (2 * Math.PI);
    const u = Math.min(1, elapsed / 90000);
    out.set(GREENHOUSE_R * Math.sin(a), GREENHOUSE_Y + 440 * u * u * (3 - 2 * u), GREENHOUSE_R * Math.cos(a));
    return a;
  }
  // Swept sphere in gate-relative coordinates. Only the moving gate uses
  // this rule; an idle or discontinuous previous sample must not mint a crossing.
  function movingGateCrossing(ship, prevShip, gate, prevGate) {
    if (ship.distanceToSquared(gate) <= GATE_R * GATE_R) return true;
    if (!prevShip || !prevGate || gate.distanceToSquared(prevGate) > 25) return false;
    const x = prevShip.x - prevGate.x,
      y = prevShip.y - prevGate.y,
      z = prevShip.z - prevGate.z;
    const dx = ship.x - gate.x - x,
      dy = ship.y - gate.y - y,
      dz = ship.z - gate.z - z;
    const len2 = dx * dx + dy * dy + dz * dz;
    if (!len2) return false;
    const t = clamp(-(x * dx + y * dy + z * dz) / len2, 0, 1);
    return (x + t * dx) ** 2 + (y + t * dy) ** 2 + (z + t * dz) ** 2 <= GATE_R * GATE_R;
  }
  function worldStats(s) {
    s.capital = s.npcKind === 'guardian' || s.npcKind === 'dreadnought';
    if (!s.capital) return;
    s.st = { ...s.st, hp: s.npcKind === 'guardian' ? 30000 : 18000, sh: 6000, regen: 0 };
    s.r = 190;
    s.def = { ...s.def, r: 190 };
    s.hp = s.st.hp;
    s.sh = s.st.sh;
  }
  function worldPose(kind, index, t) {
    if (kind !== 'civilian') {
      const hostile = kind === 'dreadnought',
        a = t * (hostile ? 0.006 : 0.009),
        r = hostile ? 1150 : 1230;
      return { p: [Math.sin(a) * r, hostile ? 1550 : 380, Math.cos(a) * r], stop: false };
    }
    const gate = SECTORS.hub.gates[index % SECTORS.hub.gates.length].p,
      angle = Math.atan2(gate[0], gate[2]) + (index < 3 ? 0.055 : -0.055),
      phase = ((t + index * 37) % 260) / 260,
      u = phase < 0.43 ? phase / 0.43 : phase < 0.55 ? 1 : phase < 0.98 ? 1 - (phase - 0.55) / 0.43 : 0,
      r = 2440 - 1740 * u;
    return {
      // Stay above the highest moving Hub disc spire (deck y <= 140, top +84)
      // while crossing the disc orbit. This route is dormant at present, but
      // must remain safe if civilian traffic is restored.
      p: [Math.sin(angle) * r, 160 + 140 * u + Math.sin(Math.PI * u) * 200, Math.cos(angle) * r],
      stop: (phase >= 0.43 && phase < 0.55) || phase >= 0.98,
    };
  }
  const gateTo = (name, to) => SECTORS[name].gates.find(g => g.to === to) || null;
  // where you appear: at the Hub's station, or beside a gate facing into the sector
  // via: the sector you jumped from (you come out of the gate that leads back there), or 'menu'/'dead'
  function sectorSpot(name, via) {
    const c = SECTORS[name];
    if (c.privateGarden) return { p: [0, 0, -290], look: [0, 0, 0], spread: 0.01 };
    if (c.station && !gateTo(name, via))
      return { p: [0, 260, -1480], look: [0, 60, 0], spread: 32, stationary: via === 'menu' };
    const g = (gateTo(name, via) || c.gates[0]).p,
      h = Math.hypot(g[0], g[2]) || 1,
      ix = -g[0] / h,
      iz = -g[2] / h,
      pad = via === 'quarry' ? 140 : 70;
    return { p: [g[0] + ix * pad, g[1], g[2] + iz * pad], look: [g[0] + ix * 600, g[1], g[2] + iz * 600], spread: 20 };
  }
  // time trials: one solo course per sector outside the Hub. Racing changes no sector rules: pirates, hunters and
  // (in Black Rim) other pilots can still shoot you, and a death or a jump out abandons the run.
  // pts: the designer's loop (gate 0 is start and finish); each gate is nudged to the nearest clear spot in the real
  // rock field, so the course is the same on server and client. r: gate radius (smaller is harder). clr: clearance kept
  // from rocks (smaller threads closer to them). hug: gates within this many metres of a rock are pulled in beside it. par: seconds for [gold, silver, bronze]; pay: one-time credits per medal.
  const RACES = {
    haven: {
      name: 'Dockside Round',
      tag: 'A little room to find your line.',
      r: 24,
      clr: 34,
      hug: 0,
      par: [40, 50, 65],
      pay: [50, 40, 30],
      pts: [
        [0, 60, -1450],
        [380, 90, -1180],
        [640, 130, -760],
        [520, 90, -260],
        [90, 40, -60],
        [-420, 20, -260],
        [-660, 0, -760],
        [-420, 40, -1200],
      ],
    },
    abyss: {
      name: 'Velvet Driftway',
      tag: 'Long bends through glowing mist.',
      r: 22,
      clr: 28,
      hug: 180,
      par: [46, 58, 76],
      pay: [70, 50, 35],
      pts: [
        [0, 60, -1520],
        [440, 120, -1160],
        [720, 180, -620],
        [520, 80, -120],
        [60, -40, 120],
        [-460, -80, -180],
        [-720, 40, -740],
        [-440, 90, -1260],
      ],
    },
    drift: {
      name: "Salvager's Elbow",
      tag: 'Tighter flying. Pirates still have other plans.',
      r: 18,
      clr: 20,
      hug: 380,
      par: [55, 70, 92],
      pay: [100, 60, 40],
      pts: [
        [0, 60, 1650],
        [-320, 170, 1320],
        [-760, 280, 1180],
        [-1000, 120, 720],
        [-720, -140, 380],
        [-260, -230, 520],
        [120, -60, 220],
        [580, 160, 420],
        [860, 260, 900],
        [480, 150, 1340],
      ],
    },
    foundry: {
      name: 'Slag Run',
      tag: 'Hot ore lanes and sharp turns.',
      r: 16,
      clr: 16,
      hug: 420,
      par: [64, 82, 108],
      pay: [120, 75, 45],
      pts: [
        [0, 60, 1680],
        [-380, 180, 1360],
        [-820, 260, 1020],
        [-960, 80, 540],
        [-640, -160, 260],
        [-180, -240, 460],
        [240, -80, 180],
        [660, 140, 420],
        [880, 240, 920],
        [460, 140, 1380],
      ],
    },
    reach: {
      name: 'Graveyard Slalom',
      tag: 'Thread the dead capital hulls.',
      r: 15,
      clr: 12,
      hug: 480,
      par: [76, 96, 126],
      pay: [140, 90, 55],
      pts: [
        [0, 60, -1760],
        [380, 220, -1440],
        [780, 380, -1040],
        [620, 140, -560],
        [160, -160, -420],
        [-340, -320, -720],
        [-780, -180, -1020],
        [-1020, 120, -680],
        [-820, 300, -220],
        [-340, 140, -60],
        [-120, -120, -520],
        [-240, -20, -1260],
      ],
    },
    rim: {
      name: 'Red Aperture',
      tag: 'The hardest line gives no shelter.',
      r: 14,
      clr: 10,
      hug: 520,
      par: [84, 105, 140],
      pay: [160, 100, 60],
      pts: [
        [0, 60, 2050],
        [360, 260, 1700],
        [760, 470, 1240],
        [560, 180, 760],
        [140, -170, 660],
        [-320, -380, 940],
        [-780, -220, 1180],
        [-1060, 110, 820],
        [-860, 330, 340],
        [-380, 160, 140],
        [-120, -140, 640],
        [-260, -40, 1480],
      ],
    },
  };
  const RACE_MEDALS = ['gold', 'silver', 'bronze'];
  const medalOf = (name, t) => {
    const p = RACES[name].par;
    for (let i = 0; i < 3; i++) if (t <= p[i]) return i;
    return -1;
  };
  // gates: [{c:[x,y,z], n:[unit normal along travel], r}] for a sector, from its own rock field and derelicts
  function raceGates(name, field, hulks) {
    const R = RACES[name],
      cfg = SECTORS[name];
    if (!R) return null;
    const rocks = (field || []).concat(hulks || []),
      V = a => new T.Vector3(...a);
    const dirs = [];
    for (let x = -1; x <= 1; x++)
      for (let y = -1; y <= 1; y++)
        for (let z = -1; z <= 1; z++) if (x || y || z) dirs.push(new T.Vector3(x, y, z).normalize());
    const pts = R.pts.map(V),
      N = pts.length,
      nrm = (ps, i) => new T.Vector3().subVectors(ps[(i + 1) % N], ps[(i + N - 1) % N]).normalize();
    const clear = (p, n) => {
      if (p.length() > cfg.size - 160) return false;
      for (const g of cfg.gates) if (p.distanceTo(V(g.p)) < GATE_R + 90) return false;
      // the ring and a 70 m run-up on both sides of it stay free of rock
      for (let k = -70; k <= 70; k += 14) {
        const q = p.clone().addScaledVector(n, k);
        for (const a of rocks) if (q.distanceTo(a.c) < (a.r0 || a.r) + (k ? 6 : R.r + R.clr)) return false;
      }
      return true;
    };
    // harder courses skim the rocks: each gate (not the start) moves in beside the nearest rock within hug metres
    if (R.hug)
      for (let i = 1; i < N; i++) {
        let best = null,
          bd = R.hug;
        for (const a of rocks) {
          const d = pts[i].distanceTo(a.c) - (a.r0 || a.r);
          if (d < bd) {
            bd = d;
            best = a;
          }
        }
        if (best) {
          const u = new T.Vector3().subVectors(pts[i], best.c).normalize();
          pts[i] = best.c.clone().addScaledVector(u, (best.r0 || best.r) + R.r + R.clr);
        }
      }
    for (let pass = 0; pass < 2; pass++)
      for (let i = 0; i < N; i++) {
        const n = nrm(pts, i),
          base = pts[i].clone();
        let got = null;
        for (let d = 0; d <= 420 && !got; d += 15)
          for (const u of d ? dirs : [dirs[0]]) {
            const q = base.clone().addScaledVector(u, d);
            if (clear(q, n)) {
              got = q;
              break;
            }
          }
        if (got) pts[i] = got;
      }
    return pts.map((p, i) => ({
      c: [Math.round(p.x), Math.round(p.y), Math.round(p.z)],
      n: nrm(pts, i)
        .toArray()
        .map(x => +x.toFixed(4)),
      r: R.r,
    }));
  }
  const CARGO = {
    interceptor: 60,
    recon: 70,
    fighter: 100,
    engineer: 130,
    lancer: 110,
    frigate: 160,
    harpoon: 110,
    mirage: 60,
    aegis: 140,
    prism: 90,
    sapper: 120,
    breaker: 100,
    breacher: 120,
    anchor: 80,
    oracle: 100,
    furnace: 110,
  };
  // OSRS curve: XP_AT[L] = total XP needed to reach level L
  const XP_AT = (() => {
    const t = [0, 0];
    let pts = 0;
    for (let l = 1; l < SKILL_MAX; l++) {
      pts += Math.floor(l + 300 * Math.pow(2, l / 7));
      t.push(Math.floor(pts / 4));
    }
    return t;
  })();
  function levelOf(xp) {
    let l = 1;
    while (l < SKILL_MAX && xp >= XP_AT[l + 1]) l++;
    return l;
  }
  const DEFAULT_MOUNT = Object.freeze({ hold: 'center', winch: 'center' });
  function mountLayout(value) {
    return {
      hold: value?.hold === 'racks' ? 'racks' : 'center',
      winch: ['port', 'starboard'].includes(value?.winch) ? value.winch : 'center',
    };
  }
  function mountHandling(hull, mount, cargoUnits) {
    const load = clamp((cargoUnits || 0) / (CARGO[hull] || 100), 0, 3),
      outboard = mount?.hold === 'racks';
    return { brake: 1 / (1 + 0.35 * load), turn: 1 / (1 + (outboard ? 0.08 : 0) + (outboard ? 0.38 : 0.06) * load) };
  }
  function cargoCap(hull, haul, fit, mount) {
    const L = levelOf(haul || 0);
    return Math.round(
      (CARGO[hull] || 100) *
        (1 + (L >= 40 ? 0.5 : L >= 25 ? 0.3 : L >= 10 ? 0.15 : 0)) *
        fitBonus(fit).cargo *
        (mount?.hold === 'racks' ? 1.3 : 1),
    );
  }
  const vkey = (x, y, z) => ((x + 128) << 16) | ((y + 128) << 8) | (z + 128);
  // v26: voxel bodies keep their cubes sorted by key in a typed array (4 bytes a cube) and look a cube up by binary search,
  // instead of a Map per body; the cube list is reordered to match, so cube numbers are the same on server and client
  const hsh3 = (x, y, z) => ((x * 73856093) ^ (y * 19349663) ^ (z * 83492791)) >>> 0;
  class VIdx {
    constructor(keys) {
      this.k = keys;
    }
    get(key) {
      const k = this.k;
      let lo = 0,
        hi = k.length - 1;
      while (lo <= hi) {
        const m = (lo + hi) >> 1,
          v = k[m];
        if (v < key) lo = m + 1;
        else if (v > key) hi = m - 1;
        else return m;
      }
      return undefined;
    }
    has(key) {
      return this.get(key) !== undefined;
    }
    get size() {
      return this.k.length;
    }
  }
  function packVox(list) {
    const n = list.length / 4,
      ord = new Int32Array(n),
      keys = new Int32Array(n);
    for (let i = 0; i < n; i++) {
      ord[i] = i;
      keys[i] = vkey(list[i * 4], list[i * 4 + 1], list[i * 4 + 2]);
    }
    ord.sort((a, b) => keys[a] - keys[b]);
    const vox = new Int8Array(n * 4),
      k2 = new Int32Array(n);
    let w = 0;
    for (let j = 0; j < n; j++) {
      const i = ord[j];
      if (w && k2[w - 1] === keys[i]) continue;
      k2[w] = keys[i];
      vox.set([list[i * 4], list[i * 4 + 1], list[i * 4 + 2], list[i * 4 + 3]], w * 4);
      w++;
    }
    return { vox: w < n ? vox.slice(0, w * 4) : vox, idx: new VIdx(w < n ? k2.slice(0, w) : k2) };
  }
  // a derelict's cells (3 m) become 1.5 m cubes with detail: panel seams, small framed windows, ragged scorched edges, greebles on top
  function fineHulk(cells, swap) {
    const has = (x, y, z) => cells.has(vkey(x, y, z)),
      out = [],
      put = (x, y, z, t) => (swap ? out.push(z, y, x, t) : out.push(x, y, z, t));
    for (const [x, y, z, t] of cells.values())
      for (let i = 0; i < 2; i++)
        for (let j = 0; j < 2; j++)
          for (let k = 0; k < 2; k++) {
            const fx = 2 * x + i,
              fy = 2 * y + j,
              fz = 2 * z + k,
              h = hsh3(fx, fy, fz);
            const outer = !has(x + (i ? 1 : -1), y, z) || !has(x, y + (j ? 1 : -1), z) || !has(x, y, z + (k ? 1 : -1));
            let tt = t;
            if (t === 3 && outer && h % 5 < 2) continue;
            if (t === 0 && outer && ((fz & 7) === 0 || h % 41 === 0)) tt = 1;
            if (t === 2) tt = j === 1 && outer ? 2 : 1;
            put(fx, fy, fz, tt);
          }
    for (const [x, y, z, t] of cells.values())
      if (t === 0 && !has(x, y + 1, z) && hsh3(x, y, z) % 13 === 0) {
        const fx = 2 * x + (hsh3(z, x, y) & 1),
          fz = 2 * z;
        put(fx, 2 * y + 2, fz, 1);
        if (hsh3(y, z, x) % 3 === 0) put(fx, 2 * y + 2, fz + 1, 1);
      }
    return out;
  }
  // Gravity units are gameplay mass per 1.5 m voxel, not real-world kilograms.
  // Integer weights and cell-space moments make add/remove exactly reversible.
  // Keep VoxelGravity.cs and the source-derived service catalog in lockstep.
  const GRAVITY = Object.freeze({
    G: 5.4,
    softening: 12,
    radiusSoftening: 0.5,
    maxAccel: 58.5,
    debrisAccel: 10.8,
    debrisSpeed: 30,
    debrisDamping: 0.15,
    debrisRadius: 6,
    sphereSurfaceLimit: 24,
    sphereEscapeLimit: 120,
  });
  const VOXEL_DENSITY = Object.freeze({
    rock: 1,
    ferrite: 3,
    lumen: 4,
    pyrene: 6,
    aetherium: 8,
    solarium: 10,
    qubite: 12,
    voidstone: 16,
  });
  function voxelMaterial(sector, id, vi, ore, hulk = false) {
    if (hulk) return ['ferrite', 'qubite', 'lumen', 'rock', 'ferrite'][ore] || 'rock';
    const hash = ((id * 73 + vi * 137) & 255) / 256;
    if (sector === 'gravlab' && ore >= 2) return ['aetherium', 'solarium', 'qubite', 'voidstone'][(id + vi) & 3];
    if (ore >= 2 && (sector === 'abyss' || sector === 'drift') && (ore >= 3 || hash < 0.58)) return 'aetherium';
    if (ore >= 2 && (sector === 'foundry' || sector === 'reach') && (ore >= 3 || hash < 0.65)) return 'solarium';
    if (ore >= 3 && sector === 'rim' && hash < 0.58) return 'voidstone';
    return ORES[ore] || 'rock';
  }
  function gravityMass(a, gone = null, sector = '') {
    let m = a.gravityMass;
    if (!m || m.sector !== sector || m.vox !== a.vox) {
      m = a.gravityMass = {
        sector,
        vox: a.vox,
        mass: 0,
        moment: new T.Vector3(),
        center: new T.Vector3(),
        removed: new Set(),
      };
      for (let vi = 0; vi < a.n; vi++) {
        const w = VOXEL_DENSITY[voxelMaterial(sector, a.id, vi, a.vox[vi * 4 + 3], a.hulk)];
        m.mass += w;
        m.moment.x += a.vox[vi * 4] * w;
        m.moment.y += a.vox[vi * 4 + 1] * w;
        m.moment.z += a.vox[vi * 4 + 2] * w;
      }
    }
    // Initial snapshots and callers replacing a mined map are reconciled without
    // rescanning the voxel grid. Live writers call gravityEdit for O(1) changes.
    if (m.gone !== gone || m.removed.size !== (gone ? gone.size : 0)) {
      for (const vi of m.removed) if (!gone || !gone.has(vi)) gravityEdit(a, vi, false, sector);
      if (gone) for (const vi of gone.keys()) gravityEdit(a, vi, true, sector);
      m.gone = gone;
    }
    m.center.copy(a.c);
    if (m.mass > 0) m.center.addScaledVector(m.moment, AST_V / m.mass);
    return m;
  }
  function gravityEdit(a, vi, removed, sector = '') {
    // Authoritative occupancy is changed separately, exactly once, before this helper.
    // Lazy first use reads that occupancy through gravityMass on the next sample.
    const m = a.gravityMass;
    if (!m || m.sector !== sector) return;
    if (!Number.isInteger(vi) || vi < 0 || vi >= a.n) throw Error('Invalid gravity voxel');
    if (m.removed.has(vi) === removed) return;
    const w = VOXEL_DENSITY[voxelMaterial(sector, a.id, vi, a.vox[vi * 4 + 3], a.hulk)] * (removed ? -1 : 1);
    m.mass += w;
    m.moment.x += a.vox[vi * 4] * w;
    m.moment.y += a.vox[vi * 4 + 1] * w;
    m.moment.z += a.vox[vi * 4 + 2] * w;
    if (removed) m.removed.add(vi);
    else m.removed.delete(vi);
  }
  // Explicit analytic sources only. Never infer a planet from a voxel radius.
  // The reciprocal form bounds both surface pull and escape speed without
  // squaring a giant radius or multiplying a giant mass. See docs/voxel-gravity.md.
  function gravitySphere(mass, radius, center, velocity = new T.Vector3()) {
    if (!(radius > 0 && Number.isFinite(radius) && mass >= 0 && Number.isFinite(mass)))
      throw new RangeError('Invalid gravity sphere');
    const surfaceGravity = mass
      ? 1 /
        ((radius / mass) * (radius / GRAVITY.G) +
          1 / GRAVITY.sphereSurfaceLimit +
          radius * (2 / GRAVITY.sphereEscapeLimit ** 2))
      : 0;
    return Object.freeze({
      mass,
      radius,
      center: Object.freeze(center.clone()),
      velocity: Object.freeze(velocity.clone()),
      surfaceGravity,
      escapeSpeed: Math.sqrt(2 * (surfaceGravity * radius)),
    });
  }
  function addSpherePull(out, pos, body, seconds, scale) {
    const { center, velocity, radius, surfaceGravity } = body;
    const dx = center.x + velocity.x * seconds - pos.x,
      dy = center.y + velocity.y * seconds - pos.y,
      dz = center.z + velocity.z * seconds - pos.z;
    // Inside, coordinates are in radii. Outside, also normalize long distances
    // before squaring. Non-representable separations contribute no pull.
    const unit = Math.max(radius, Math.abs(dx), Math.abs(dy), Math.abs(dz));
    if (!Number.isFinite(unit)) return;
    const x = dx / unit,
      y = dy / unit,
      z = dz / unit,
      d2 = x * x + y * y + z * z,
      r = radius / unit;
    // C1 join: a uniform core tapered to zero density at the surface, then 1/d².
    const k = surfaceGravity * scale * (d2 <= r * r ? 2.5 - 1.5 * d2 : (r * r) / (d2 * Math.sqrt(d2)));
    out.x += x * k;
    out.y += y * k;
    out.z += z * k;
  }
  function gravityAt(pos, world, maxAccel = GRAVITY.maxAccel, spheres = null, seconds = 0) {
    const out = new T.Vector3(),
      cfg = world && SECTORS[world.sector];
    if (!cfg?.gravity) return out;
    const scale = world.gravityScale ?? cfg.gravityScale ?? 1;
    for (const a of world.rocks) {
      if (!a.vox || !a.n) continue; // Structures are anchored, never point-mass sources.
      const m = gravityMass(a, goneOf(a, world.mined), world.sector);
      if (m.mass <= 0) continue;
      // Keep the per-source loop allocation-free when many pilots and projectiles share the field.
      const dx = m.center.x - pos.x,
        dy = m.center.y - pos.y,
        dz = m.center.z - pos.z,
        r2 = dx * dx + dy * dy + dz * dz;
      if (r2 <= 1e-18) continue;
      const soft = Math.max(GRAVITY.softening, a.r * GRAVITY.radiusSoftening),
        factor = (GRAVITY.G * m.mass * scale) / ((r2 + soft * soft) * Math.sqrt(r2));
      out.x += dx * factor;
      out.y += dy * factor;
      out.z += dz * factor;
    }
    // No game world supplies spheres. Synthetic fixtures share sector gating and the single vector cap.
    if (spheres) for (const body of spheres) addSpherePull(out, pos, body, seconds, scale);
    const length = out.length();
    if (length > maxAccel) out.multiplyScalar(maxAccel / length);
    return out;
  }
  function gravityKick(pos, velocity, dt, world, maxAccel = GRAVITY.maxAccel) {
    const acceleration = gravityAt(pos, world, maxAccel);
    velocity.addScaledVector(acceleration, dt);
    return acceleration;
  }
  function gravityDebris(p, v, dt, world) {
    if (!SECTORS[world?.sector]?.gravity) return;
    // Conservative bounding-sphere surface keeps hackable wrecks outside even
    // concave mined bodies. Small substeps and a speed cap prevent tunnelling.
    const steps = Math.max(1, Math.ceil(dt * 60)),
      h = dt / steps;
    for (let step = 0; step < steps; step++) {
      gravityKick(p, v, h, world, GRAVITY.debrisAccel);
      v.multiplyScalar(Math.exp(-h * GRAVITY.debrisDamping));
      if (v.length() > GRAVITY.debrisSpeed) v.setLength(GRAVITY.debrisSpeed);
      p.addScaledVector(v, h);
      for (const a of world.rocks) {
        if (!a.vox || a.r <= 0) continue;
        const surface = a.r + GRAVITY.debrisRadius;
        if (p.distanceToSquared(a.c) >= surface * surface) continue;
        const d = p.clone().sub(a.c),
          length = d.length();
        if (length < 1e-9) d.set(0, 1, 0);
        else d.multiplyScalar(1 / length);
        p.copy(a.c).addScaledVector(d, surface);
        const inward = v.dot(d);
        if (inward < 0) v.addScaledVector(d, -inward);
        v.multiplyScalar(Math.exp(-h * 4));
      }
    }
  }
  function genGravityField() {
    // Retain the six original fixtures, including their cell order and IDs.
    const specs = [
        [-400, 0, -150, 10],
        [-180, 0, -150, 14],
        [250, 40, -500, 6],
        [500, -40, -100, 18],
        [0, 0, 600, 48],
        [420, 80, 220, 12],
      ],
      field = [];
    // A tilted debris belt around the planetoid, well outside its close-orbit path.
    const belt = [9, 4, 6, 13, 5, 8, 3, 10, 6, 15, 7, 5, 11, 3, 7, 4];
    for (let i = 0; i < belt.length; i++) {
      const t = (2 * Math.PI * i) / belt.length,
        r = 340 + ((i * 47) % 75);
      specs.push([
        Math.round(r * Math.cos(t)),
        Math.round(138 * Math.sin(t)),
        600 + Math.round(r * Math.sin(t)),
        belt[i],
      ]);
    }
    // The negative-Z approach from the Hub stays clear. Keep a straight run
    // through both the carrier's hangar and the bored moon on the other flank.
    specs.push(
      [680, -40, -495, 32, 'tunnel'],
      [860, 25, -640, 7],
      [808, -102, -545, 12],
      [560, 70, -620, 5],
      [485, 96, -525, 10],
      [520, 56, -435, 3],
      [430, -85, -320, 8],
      [785, -175, -15, 21],
      [905, -240, 165, 14],
      [1050, -280, 245, 5],
      [-1020, 18, -570, 13],
      [-920, -60, -430, 5],
      [-850, -165, -255, 8],
      [-555, -210, -315, 3],
      [-950, 325, -200, 9],
      [-815, 230, 295, 24],
      [-720, 335, 385, 6],
      [-605, 350, 465, 10],
    );
    for (const [x, y, z, r, kind] of specs) {
      const list = [],
        id = field.length,
        shape = kind || (id < 6 ? 'solid' : 'pocked');
      for (let X = -r; X <= r; X++)
        for (let Y = -r; Y <= r; Y++)
          for (let Z = -r; Z <= r; Z++) {
            if (shape === 'solid') {
              if (X * X + Y * Y + Z * Z <= r * r) list.push(X, Y, Z, id === 2 ? 0 : 2 + ((X + Y + Z) & 1));
              continue;
            }
            // Vary aspect, tilt and facets. Cut impact scars through alternating
            // ore seams so each well depends on which face the pilot mines.
            const u = X + ((id % 5) - 2) * 0.15 * Y,
              d2 = u * u + Y * Y * (1 + (id % 4) * 0.38) + Z * Z * (1 + (id % 3) * 0.45),
              edge = (hsh3((X >> 2) + id, Y >> 2, Z >> 2) % 15) / 100;
            if (d2 > r * r * (1 - edge)) continue;
            if (shape === 'tunnel' && X * X + Y * Y <= 11 * 11) continue;
            if ((u - r * 0.5) ** 2 + Y * Y + (Z + r * 0.5) ** 2 < (r * 0.32) ** 2) continue;
            const seam = (X + 2 * Y + Z + id) & 15;
            list.push(X, Y, Z, d2 < r * r * 0.34 ? 3 : seam < 2 ? 2 : seam < 5 ? 1 : 0);
          }
      const { vox, idx } = packVox(list),
        a = { id, c: new T.Vector3(x, y, z), vox, idx, n: vox.length / 4, tint: id % 4, r: 0, shape };
      astRadius(a, null);
      a.r0 = a.r;
      field.push(a);
    }
    return field;
  }
  function genField(seed, cfg) {
    cfg = cfg || SECTORS.haven;
    if (cfg.gravityLab) return genGravityField();
    if (!cfg.n) return [];
    const r = rng(seed),
      R = (a, b) => a + r() * (b - a),
      field = [],
      gps = cfg.gates.map(g => new T.Vector3(...g.p)),
      size = cfg.size || ARENA;
    let tries = 0;
    // about half the rocks gather in a few clusters (mining spots worth flying to), the rest are scattered
    const clusters = [];
    for (let i = 0; i < (cfg.cl || 6); i++)
      clusters.push(
        new T.Vector3(R(-1, 1), R(-0.3, 0.3), R(-1, 1)).normalize().multiplyScalar(R(size * 0.3, size * 0.8)),
      );
    while (field.length < cfg.n && tries++ < 9000) {
      let c;
      if (r() < (cfg.clf || 0.5)) {
        const k = clusters[Math.floor(r() * clusters.length)];
        c = k
          .clone()
          .add(new T.Vector3(R(-1, 1), R(-0.6, 0.6), R(-1, 1)).normalize().multiplyScalar(R(30, size * 0.14)));
      } else c = new T.Vector3(R(-1, 1), R(-0.45, 0.45), R(-1, 1)).normalize().multiplyScalar(R(160, size - 120));
      const dist = c.length();
      // size classes: pebbles, ordinary rocks, and the odd giant
      const sz = r(),
        rc =
          sz < 0.14
            ? Math.round(R(2, 3))
            : sz > 0.88
              ? Math.round(R(7, 9.5))
              : Math.round(R(3, Math.min(6.6, 4.2 + dist / 260)) + cfg.rich),
        rad = (rc * 1.5 + 1) * AST_C;
      if (gps.some(gp => c.distanceTo(gp) < rad + 130)) continue;
      if (Math.hypot(c.x, c.z) < RING.R + RING.r + rad + 30 && Math.abs(c.y) < RING.r + rad + 30) continue;
      if (c.length() + rad > size - 40 || field.some(a => a.c.distanceTo(c) < a.r0 + rad + 30)) continue;
      const lobes = [[0, 0, 0, rc]];
      for (let i = 0; i < 2; i++) {
        const d = new T.Vector3(R(-1, 1), R(-1, 1), R(-1, 1)).normalize().multiplyScalar(rc * R(0.4, 0.75));
        lobes.push([d.x, d.y, d.z, rc * R(0.45, 0.7)]);
      }
      const rich = clamp((dist - 260) / (size * 0.65) + cfg.rich * 0.6, 0, 1.6),
        seams = [],
        ns = r() < 0.3 + rich * 0.7 ? 1 + Math.floor(r() * (1 + rich * 3)) : 0;
      for (let i = 0; i < ns; i++)
        seams.push([
          R(-rc, rc),
          R(-rc, rc),
          R(-rc, rc),
          R(1.1, 2.1) * (1 + cfg.rich * 0.55),
          cfg.qub && r() < cfg.qub ? 3 : cfg.rich && r() < 0.4 ? 2 : 1,
        ]);
      // shapes: big rocks may be bored through by tunnels or hollowed out (with ways in); some are pocked with craters
      const roll = r(),
        shape = rc >= 7 && roll < 0.3 ? 'hollow' : rc >= 6 && roll < 0.62 ? 'tunnel' : roll < 0.8 ? 'pocked' : 'solid',
        cuts = [];
      if (shape === 'tunnel')
        for (let i = 0, n = 1 + (r() < 0.4 ? 1 : 0); i < n; i++) {
          const d = new T.Vector3(R(-1, 1), R(-0.5, 0.5), R(-1, 1)).normalize(),
            o = new T.Vector3(R(-1, 1), R(-1, 1), R(-1, 1)).multiplyScalar(rc * 0.25);
          cuts.push({ k: 'cyl', o, d, r: R(2.7, 3.3) });
        }
      if (shape === 'hollow') {
        cuts.push({ k: 'ball', o: new T.Vector3(), r: rc - 2.2 });
        for (let i = 0, n = 1 + Math.floor(r() * 2); i < n; i++)
          cuts.push({
            k: 'ball',
            o: new T.Vector3(R(-1, 1), R(-0.5, 0.5), R(-1, 1)).normalize().multiplyScalar(rc),
            r: R(3, 3.8),
          });
      }
      if (shape === 'pocked')
        for (let i = 0, n = 3 + Math.floor(r() * 4); i < n; i++)
          cuts.push({
            k: 'ball',
            o: new T.Vector3(R(-1, 1), R(-1, 1), R(-1, 1)).normalize().multiplyScalar(rc * R(0.85, 1.1)),
            r: R(1.2, Math.max(1.6, rc * 0.35)),
          });
      // a rare core: the next ore up from the rock's richest seam (Lumen inside plain rocks, Pyrene inside Lumen rocks)
      const coreR = shape !== 'hollow' && rc >= 4 && r() < 0.6 ? rc * R(0.3, 0.42) : 0,
        coreOre = Math.min(2, 1 + seams.reduce((m, q) => Math.max(m, q[4]), 0));
      const cut = (x, y, z) => {
        for (const q of cuts) {
          if (q.k === 'ball') {
            if ((x - q.o.x) ** 2 + (y - q.o.y) ** 2 + (z - q.o.z) ** 2 <= q.r * q.r) return true;
          } else {
            const px = x - q.o.x,
              py = y - q.o.y,
              pz = z - q.o.z,
              t = px * q.d.x + py * q.d.y + pz * q.d.z;
            if (px * px + py * py + pz * pz - t * t <= q.r * q.r) return true;
          }
        }
        return false;
      };
      const list = [],
        m = 2 * (Math.ceil(rc * 1.5) + 1);
      for (let X = -m; X <= m; X++)
        for (let Y = -m; Y <= m; Y++)
          for (let Z = -m; Z <= m; Z++) {
            const x = X / 2,
              y = Y / 2,
              z = Z / 2;
            let inside = false;
            for (const L of lobes)
              if ((x - L[0]) ** 2 + (y - L[1]) ** 2 + (z - L[2]) ** 2 <= L[3] * L[3]) {
                inside = true;
                break;
              }
            if (!inside || cut(x, y, z)) continue;
            let ore = 0;
            if (coreR && x * x + y * y + z * z <= coreR * coreR) ore = coreOre;
            else
              for (const q of seams)
                if ((x - q[0]) ** 2 + (y - q[1]) ** 2 + (z - q[2]) ** 2 <= q[3] * q[3]) {
                  ore = q[4];
                  break;
                }
            list.push(X, Y, Z, ore);
          }
      if (list.length < 48) continue;
      const { vox, idx } = packVox(list);
      const a = { id: field.length, c, vox, idx, n: vox.length / 4, tint: Math.floor(r() * 4), r: 0, r0: rad, shape };
      // Packed X,Y,Z are twice the generation coordinates. Preserve the core boundary, not an ore heuristic.
      a.coreRadiusSq = 4 * coreR * coreR;
      astRadius(a, null);
      a.r0 = a.r;
      field.push(a);
    }
    return field;
  }
  // Large sector landmarks are client-only art, but their solid-looking parts must
  // not bury mineable rocks. Profiles describe the major solid primitives from the
  // matching NativeMegastructure classes in source/world metres. Keep this pass
  // after hulk generation: moving field positions earlier changes hulk RNG,
  // voxel shapes, salvage spots and saved rock-ID correspondence.
  const landmarkBox = (scale, x, y, z, w, h, d) => ({
    kind: 'box',
    x: x * scale,
    y: y * scale,
    z: z * scale,
    hx: (w * scale) / 2,
    hy: (h * scale) / 2,
    hz: (d * scale) / 2,
  });
  const landmarkCylinder = (scale, x, z, radius, lowY, highY) => ({
    kind: 'cylinder',
    x: x * scale,
    z: z * scale,
    radius: radius * scale,
    lowY: lowY * scale,
    highY: highY * scale,
  });
  const landmarkRing = (scale, radius, y, radialHalf, verticalHalf) => ({
    kind: 'ring',
    radius: radius * scale,
    y: y * scale,
    radialHalf: radialHalf * scale,
    verticalHalf: verticalHalf * scale,
  });
  const landmarkVerticalRing = (scale, radius, radialHalf, depthHalf) => ({
    kind: 'ringXY',
    radius: radius * scale,
    radialHalf: radialHalf * scale,
    depthHalf: depthHalf * scale,
  });
  const LANDMARK_SOLIDS = {
    // Solara Relay: twin armored boom/truss spines. The translucent sails stay open.
    424242: [
      ...[-1, 1].flatMap(side => [
        landmarkBox(1.48, side * 710, 0, 0, 860, 200, 140),
        landmarkBox(1.48, 0, side * 515, 0, 160, 500, 160),
      ]),
      landmarkVerticalRing(1.48, 248, 35, 70),
    ],
    // Haven Sanctuary: occupied stone terraces and the tapered rock keel only.
    619421: [
      landmarkCylinder(1.48, 0, 0, 640, -58, 0),
      ...(() => {
        const radii = [590, 525, 450, 370, 285, 205, 130, 72, 32],
          heights = [32, 34, 36, 36, 36, 34, 32, 28, 24],
          levels = [];
        let y = -58;
        for (let i = 0; i < radii.length; i++) {
          y -= heights[i];
          levels.push(landmarkCylinder(1.48, 0, 0, radii[i], y, y + heights[i] + 2));
        }
        return levels;
      })(),
      landmarkCylinder(1.48, 15, 35, 475, 0, 64),
      landmarkCylinder(1.48, 7.5, 45, 325, 64, 126),
    ],
    // Velvet Abyss bell is a hollow shell: preserve its open interior.
    518827: [
      ...Array.from({ length: 26 }, (_, layer) => {
        const t = (layer + 0.5) / 26,
          radius = 485 * Math.pow(1 - t * 0.94, 0.54) + 275 * Math.pow(1 - t, 3.6),
          y = 40 + t * 740;
        return landmarkRing(1.5, radius, y, 24, 740 / 52);
      }),
      landmarkRing(1.5, 795, 18, 39, 22),
    ],
    // Wreck Wall: the three thick hull cores on either side of the canyon.
    977531: [-1, 1].flatMap(side => [
      landmarkBox(1.48, side * 760, -20, 0, 740, 430, 310),
      landmarkBox(1.48, side * 960, 20, 0, 360, 510, 340),
      landmarkBox(1.48, side * 620, -150, 0, 460, 180, 280),
    ]),
    // Orbital Smelter: the two refinery shafts, collars and molten-vat cores.
    734919: [-1, 1].flatMap(side => [
      landmarkBox(1.48, side * 175, 65, 0, 235, 390, 395),
      landmarkBox(1.48, side * 175, 475, 0, 300, 430, 500),
      landmarkBox(1.48, side * 185, 825, 0, 295, 240, 465),
      landmarkBox(1.48, side * 200, -390, 0, 320, 530, 525),
      landmarkBox(1.48, side * 185, -740, 0, 260, 145, 445),
    ]),
    // Shattered Reach: four opaque foundation layers on each side of the canyon.
    842161: [-1, 1].flatMap(side => [
      landmarkBox(1.48, side * 735, -150, 0, 990, 290, 2360),
      landmarkBox(1.48, side * 745, -20, 0, 950, 65, 2280),
      landmarkBox(1.48, side * 740, -345, 0, 820, 120, 2060),
      landmarkBox(1.48, side * 740, -440, 0, 620, 80, 1720),
    ]),
    // Sovereign Slab: intact upper/lower armor wings, not the blasted chasm.
    660613: [-1, 1].flatMap(side => [
      landmarkBox(1.46, side * 1360, 235, 0, 880, 390, 1080),
      landmarkBox(1.46, side * 1360, -235, 0, 880, 390, 1080),
      landmarkBox(1.46, side * 1360, 0, 0, 860, 95, 980),
      ...[-395, -133, 129, 391].map(y => landmarkBox(1.46, side * 690, y, 0, 460, 26, 1020)),
    ]),
    // Crucible Crown: the opaque twin horn bases; keep the warfront center open.
    909091: [
      ...[-1, 1].flatMap(side => [
        landmarkBox(1.48, side * 820, -480, 0, 290, 820, 440),
        landmarkBox(1.48, side * 985, -540, 0, 195, 640, 360),
      ]),
      landmarkRing(1.48, 320, 590, 26, 34),
    ],
    // Strike Vault: actual circular containment rails and translucent curtain.
    717173: [
      landmarkRing(1.48, 940, -155, 55, 34),
      landmarkRing(1.48, 740, -155, 36, 24),
      landmarkRing(1.48, 705, 525, 32, 22),
      landmarkRing(1.48, 720, 185, 7, 320),
      ...Array.from({ length: 16 }, (_, layer) => {
        const phi = ((layer + 0.5) / 16) * (Math.PI * 0.47);
        return landmarkRing(1.48, Math.cos(phi) * 710, -185 - Math.sin(phi) * 440, 8, 440 / 32);
      }),
    ],
  };
  const clearedLandmarkFields = new WeakSet();
  function landmarkIntersects(center, radius, solids) {
    for (const solid of solids) {
      let a, b;
      if (solid.kind === 'box') {
        const dx = Math.max(0, Math.abs(center.x - solid.x) - solid.hx),
          dy = Math.max(0, Math.abs(center.y - solid.y) - solid.hy),
          dz = Math.max(0, Math.abs(center.z - solid.z) - solid.hz);
        if (dx * dx + dy * dy + dz * dz < radius * radius) return true;
      } else if (solid.kind === 'cylinder') {
        a = Math.max(0, Math.hypot(center.x - solid.x, center.z - solid.z) - solid.radius);
        b = Math.max(0, solid.lowY - center.y, center.y - solid.highY);
        if (a * a + b * b < radius * radius) return true;
      } else if (solid.kind === 'ring') {
        a = Math.max(0, Math.abs(Math.hypot(center.x, center.z) - solid.radius) - solid.radialHalf);
        b = Math.max(0, Math.abs(center.y - solid.y) - solid.verticalHalf);
        if (a * a + b * b < radius * radius) return true;
      } else if (solid.kind === 'ringXY') {
        a = Math.max(0, Math.abs(Math.hypot(center.x, center.y) - solid.radius) - solid.radialHalf);
        b = Math.max(0, Math.abs(center.z) - solid.depthHalf);
        if (a * a + b * b < radius * radius) return true;
      }
    }
    return false;
  }
  function clearLandmarkRocks(seed, cfg, field, hulks) {
    const solids = LANDMARK_SOLIDS[seed];
    if (!solids || !field.length) return;
    if (clearedLandmarkFields.has(field)) throw Error('Landmark field cleared twice for seed ' + seed);
    const size = cfg.size || ARENA,
      gates = cfg.gates.map(g => new T.Vector3(...g.p)),
      original = [];
    try {
      for (const rock of field) {
        const radius = rock.r0 + 45;
        if (!landmarkIntersects(rock.c, radius, solids)) continue;
        original.push([rock, rock.c.clone()]);
        const random = rng((seed ^ Math.imul(rock.id + 1, 0x9e3779b9)) >>> 0),
          maxDistance = size - rock.r0 - 80,
          minDistance = Math.min(maxDistance, Math.max(size * 0.62, rock.c.length()));
        let placed = false;
        for (let attempt = 0; attempt < 2048; attempt++) {
          const distance = minDistance + random() * (maxDistance - minDistance),
            y = (random() * 0.7 - 0.35) * distance,
            angle = random() * Math.PI * 2,
            flat = Math.sqrt(distance * distance - y * y),
            candidate = new T.Vector3(Math.cos(angle) * flat, y, Math.sin(angle) * flat);
          if (
            landmarkIntersects(candidate, radius, solids) ||
            gates.some(g => candidate.distanceTo(g) < rock.r0 + 180) ||
            field.some(other => other !== rock && candidate.distanceTo(other.c) < rock.r0 + other.r0 + 45) ||
            hulks.some(hulk => candidate.distanceTo(hulk.c) < rock.r0 + hulk.r0 + 65)
          )
            continue;
          rock.c.copy(candidate);
          placed = true;
          break;
        }
        if (!placed) throw Error('No clear landmark rock position for seed ' + seed + ' id ' + rock.id);
      }
      clearedLandmarkFields.add(field);
    } catch (error) {
      for (const [rock, center] of original) rock.c.copy(center);
      throw error;
    }
  }
  function hulkCells(r, R, L, W, H, sym) {
    const cells = new Map(),
      put = (x, y, z, t) => cells.set(vkey(x, y, z), [x, y, z, t]),
      del = (x, y, z) => cells.delete(vkey(x, y, z));
    const hw = z => {
        const t = (z + L / 2) / L;
        return (W / 2) * (t > 0.7 ? 1 - ((t - 0.7) / 0.3) * 0.7 : 1);
      },
      hh = z => {
        const t = (z + L / 2) / L;
        return (H / 2) * (t > 0.75 ? 1 - ((t - 0.75) / 0.25) * 0.55 : 1);
      };
    for (let z = -Math.floor(L / 2); z <= Math.floor(L / 2); z++) {
      const a = hw(z),
        b = hh(z),
        bulk = z % 9 === 0 && Math.abs(z) < L / 2 - 3;
      for (let x = -Math.ceil(a); x <= Math.ceil(a); x++)
        for (let y = -Math.ceil(b); y <= Math.ceil(b); y++) {
          const o = (x / a) ** 2 + (y / b) ** 2;
          if (o > 1) continue;
          const shell = (x / Math.max(1, a - 1.3)) ** 2 + (y / Math.max(1, b - 1.3)) ** 2 > 1,
            end = Math.abs(z) >= Math.floor(L / 2) - 1;
          // bulkheads every 9 cubes, each with a door big enough for a frigate
          if (shell || end || (bulk && x * x + y * y > 3.4 * 3.4))
            put(x, y, z, Math.abs(y - Math.round(b * 0.35)) < 1 && z % 4 === 0 ? 1 : 0);
        }
    }
    if (!sym) {
      // bridge tower with windows, toward the stern
      const zb = -Math.floor(L / 2) + 5;
      for (let x = -2; x <= 2; x++)
        for (let y = 0; y <= 3; y++)
          for (let z = zb; z <= zb + 5; z++)
            put(x, Math.ceil(hh(z)) + y, z, y === 2 && z === zb + 5 && Math.abs(x) < 2 ? 2 : 0);
      // engines at the stern, long dead
      for (const ex of [-3, 3])
        for (let z = -Math.floor(L / 2) - 4; z < -Math.floor(L / 2); z++)
          for (let x = ex - 1; x <= ex + 1; x++)
            for (let y = -1; y <= 1; y++) put(x, y, z, z === -Math.floor(L / 2) - 4 ? 4 : 1);
    }
    // breaches torn through the hull (ways in), scorched around the edges
    const breaches = [];
    for (let i = 0, n = 3 + Math.floor(r() * 3); i < n; i++) {
      const z = R(-L / 2 + 4, L / 2 - 6),
        ang = R(0, Math.PI * 2);
      breaches.push([Math.cos(ang) * hw(z), Math.sin(ang) * hh(z), z, R(3, 4.2)]);
    }
    for (const [bx, by, bz, br] of breaches)
      for (const [k, v] of [...cells]) {
        const d = (v[0] - bx) ** 2 + (v[1] - by) ** 2 + (v[2] - bz) ** 2;
        if (d <= br * br) cells.delete(k);
        else if (d <= (br + 1.5) ** 2 && v[3] === 0) v[3] = 3;
      }
    // sometimes broken in two: a gap a ship can fly through
    if (r() < 0.5) {
      const zc = Math.round(R(-L / 4, L / 4));
      for (const [k, v] of [...cells]) if (v[2] >= zc && v[2] < zc + 4) cells.delete(k);
    }
    // symmetric hull (the ranked arena): keep only cubes whose 180-degree twin exists, so both teams face the same wreck; bridge amidships
    if (sym) {
      const drop = [];
      for (const [k, v] of cells) {
        const w = cells.get(vkey(-v[0], v[1], -v[2]));
        if (!w) drop.push(k);
        else if (w[3] === 3) v[3] = 3;
      }
      for (const k of drop) cells.delete(k);
      for (let x = -2; x <= 2; x++)
        for (let y = 0; y <= 3; y++)
          for (let z = -3; z <= 3; z++)
            put(x, Math.ceil(hh(z)) + y, z, y === 2 && Math.abs(z) === 3 && Math.abs(x) < 2 ? 2 : y === 3 ? 1 : 0);
    }
    return { cells, hw, hh };
  }
  // ---------- derelict capital ships: big hollow voxel hulls with breaches and bulkhead doors to hide in, and spots for loot containers
  // cube types: 0 hull plate, 1 dark trim, 2 lit window, 3 scorched, 4 dead engine glow
  // Meridian sits broadside to the Hub approach. Author directly on the fine
  // grid so collision, render geometry and the mass calculation share every cut.
  function meridianHulk() {
    const list = [],
      c = new T.Vector3(-665, 95, -365),
      L = 118,
      hull = (x, y, z) => {
        if (x < -86 || x > 116) return false;
        const ay = Math.abs(y),
          az = Math.abs(z),
          taper = Math.max(0, Math.floor((x - 50) / 6));
        if (Math.abs(x) <= 17 && ay <= 10) return false; // 52.5 × 31.5 m through-bay
        if (x >= 72 && az <= 5) return false; // forked prow
        if (ay > 15 - taper || az > 21 - Math.floor(taper / 2) || ay + az > 30 - taper) return false;
        return true;
      };
    for (let x = -86; x <= 116; x++)
      for (let y = -15; y <= 15; y++)
        for (let z = -21; z <= 21; z++) {
          if (!hull(x, y, z)) continue;
          const ax = Math.abs(x),
            ay = Math.abs(y),
            az = Math.abs(z),
            rib = x % 10 === 0;
          if (
            hull(x - 1, y, z) &&
            hull(x + 1, y, z) &&
            hull(x, y - 1, z) &&
            hull(x, y + 1, z) &&
            hull(x, y, z - 1) &&
            hull(x, y, z + 1) &&
            !(rib && (ay >= 12 || az >= 18))
          )
            continue;
          // Lost starboard plating exposes the frames. Keep the bay mouth intact.
          const scar = (x - 41) ** 2 + (y - 2) ** 2 + (z + 20) ** 2 + (hsh3(x, y, z) % 42);
          if (scar < 185 && !rib) continue;
          let t = 0;
          if (scar < 255) t = rib ? 1 : 3;
          else if (ax <= 19 && ay <= 12) t = az >= 20 || z % 10 === 0 ? 2 : 1;
          else if (y === 6 && az >= 16 && x % 4 !== 0) t = 2;
          else if (rib || ay <= 2 || az <= 2 || (x >= 60 && x <= 65)) t = 1;
          list.push(x, y, z, t);
        }
    // Stepped island, glazed bridge wings, antennae and a broken aerial.
    for (let y = 16; y <= 33; y++) {
      const deck = y >= 26,
        w = deck ? 15 : 11 - Math.floor((y - 16) / 2),
        b = deck ? 19 - Math.abs(y - 29) : 7;
      for (let x = -w; x <= w; x++)
        for (let z = -b; z <= b; z++) {
          if (Math.abs(z) < b && Math.abs(x) < w && y !== 26 && y !== 33) continue;
          const glass = (y === 29 || y === 30) && x % 5 !== 0;
          list.push(x - 39, y, z, glass ? 2 : y === 26 || y === 31 || x % 6 === 0 ? 1 : 0);
        }
    }
    for (const [x, top] of [
      [-52, 41],
      [-47, 47],
      [-45, 40],
      [-28, 37],
    ])
      for (let y = 34; y <= top; y++) list.push(x, y, 0, y === top ? 4 : 1);
    // Four fluted drives with recessed hot cores. One nacelle has torn away.
    for (const z0 of [-23, 23])
      for (const y0 of [-8, 8]) {
        const broken = z0 < 0 && y0 > 0;
        for (let x = -118; x <= -60; x++) {
          const radius = x < -106 ? 7 : x < -98 ? 5 : x > -68 ? 6 : 8;
          for (let y = -radius; y <= radius; y++)
            for (let z = -radius; z <= radius; z++) {
              const rr = y * y + z * z;
              if (rr > radius * radius || (rr < (radius - 1.3) ** 2 && x !== -109 && x !== -60)) continue;
              if (broken && x < -91 + (hsh3(x, y, z) % 7)) continue;
              const t = broken && x < -84 ? 3 : x === -109 ? 4 : x < -98 || x % 9 === 0 ? 1 : 0;
              list.push(x, y + y0, z + z0, t);
            }
        }
      }
    const { vox, idx } = packVox(list),
      h = {
        id: 1000,
        hulk: true,
        c,
        vox,
        idx,
        n: vox.length / 4,
        spots: [],
        swap: true,
        L,
        ...hulkSeg(c, true, L, 32, 48),
      };
    h.r0 = astRadius(h, null);
    return h;
  }
  function genHulks(seed, cfg, field) {
    if (cfg.gravityLab) return [meridianHulk()];
    if (LANDMARK_SOLIDS[seed] && clearedLandmarkFields.has(field))
      throw Error('genHulks called twice on a cleared landmark field');
    const r = rng(seed ^ 0x5bd1e995),
      R = (a, b) => a + r() * (b - a),
      out = [],
      size = cfg.size || ARENA,
      gps = cfg.gates.map(g => new T.Vector3(...g.p));
    let tries = 0;
    while (out.length < (cfg.hulks || 0) && tries++ < 400) {
      const L = Math.round(R(34, 44)),
        W = Math.round(R(10, 13)),
        H = Math.round(R(8, 10)),
        rad = (L / 2 + 3) * AST_C,
        c = new T.Vector3(R(-1, 1), R(-0.25, 0.25), R(-1, 1)).normalize().multiplyScalar(R(500, size - rad - 120));
      if (
        gps.some(gp => c.distanceTo(gp) < rad + 250) ||
        c.length() < rad + (cfg.station ? 950 : 300) ||
        field.some(a => a.c.distanceTo(c) < a.r0 + rad + 40) ||
        out.some(h => h.c.distanceTo(c) < h.r + rad + 80)
      )
        continue;
      const swap = r() < 0.5,
        { cells, hh } = hulkCells(r, R, L, W, H, false);
      const { vox, idx } = packVox(fineHulk(cells, swap));
      // container spots: inside the hull between bulkheads (world space)
      const spots = [];
      for (let z = -Math.floor(L / 2) + 5; z < Math.floor(L / 2) - 6; z += 9) {
        const lz = z + 4;
        spots.push(c.clone().add(new T.Vector3(swap ? lz : 0, -(hh(lz) - 2.4), swap ? 0 : lz).multiplyScalar(AST_C)));
      }
      const h = {
        id: 1000 + out.length,
        hulk: true,
        c,
        vox,
        idx,
        n: vox.length / 4,
        r: 0,
        r0: 0,
        spots,
        swap,
        L,
        ...hulkSeg(c, swap, L, W, H),
      };
      astRadius(h, null);
      h.r0 = h.r;
      out.push(h);
    }
    clearLandmarkRocks(seed, cfg, field, out);
    return out;
  }
  const hulkSeg = (c, swap, L, W, H) => {
    const d = new T.Vector3(swap ? 1 : 0, 0, swap ? 0 : 1).multiplyScalar((L / 2) * AST_C);
    return { seg: [c.clone().sub(d), c.clone().add(d)], hr: (Math.max(W, H) / 2 + 2) * AST_C };
  };
  // ---------- ranked arena: static voxel rocks for cover (no ore) in pairs turned 180 degrees about the vertical axis, so the map
  // is the same for both teams, plus one derelict capital ship lying across the middle under the ring (cover, and a way through to B)
  const ARENA_HULK = { seed: 0x4a11, L: 64, W: 16, H: 12, y: -88, n: 3 };
  function arenaHulk() {
    const r = rng(ARENA_HULK.seed),
      R = (a, b) => a + r() * (b - a),
      { L, W, H } = ARENA_HULK,
      c = new T.Vector3(-AST_V / 2, ARENA_HULK.y, -AST_V / 2);
    const { cells } = hulkCells(r, R, L, W, H, true);
    // more breaches than a sector wreck: every one (and its twin) is a way in
    for (let i = 0; i < ARENA_HULK.n; i++) {
      const z = R(-L / 2 + 5, L / 2 - 5),
        a = R(0, Math.PI * 2),
        br = R(3.4, 4.6),
        hw = W / 2,
        hh = H / 2;
      for (const sg of [1, -1]) {
        const bx = Math.cos(a) * hw * sg,
          by = Math.sin(a) * hh,
          bz = z * sg;
        for (const [k, v] of [...cells]) {
          const d = (v[0] - bx) ** 2 + (v[1] - by) ** 2 + (v[2] - bz) ** 2;
          if (d <= br * br) cells.delete(k);
          else if (d <= (br + 1.5) ** 2 && v[3] === 0) v[3] = 3;
        }
      }
    }
    const { vox, idx } = packVox(fineHulk(cells, true)); // lies along x (from A toward C)
    const h = {
      id: 1000,
      hulk: true,
      c,
      vox,
      idx,
      n: vox.length / 4,
      r: 0,
      r0: 0,
      spots: [],
      swap: true,
      L,
      ...hulkSeg(c, true, L, W, H),
    };
    astRadius(h, null);
    h.r0 = h.r;
    return h;
  }
  // one cover rock: overlapping lobes (stretched into slabs or spires on some), then tunnels, hollows or craters cut out
  function arenaRock(r, R, rc) {
    const kind = r(),
      st =
        kind < 0.18
          ? [R(1.3, 1.7), R(0.45, 0.6), R(1.1, 1.5)]
          : kind < 0.3
            ? [R(0.55, 0.7), R(1.5, 1.9), R(0.55, 0.7)]
            : [1, 1, 1];
    const lobes = [[0, 0, 0, rc]];
    for (let i = 0, n = 1 + Math.floor(r() * 3); i < n; i++) {
      const d = new T.Vector3(R(-1, 1), R(-1, 1), R(-1, 1)).normalize().multiplyScalar(rc * R(0.45, 0.85));
      lobes.push([d.x, d.y, d.z, rc * R(0.4, 0.72)]);
    }
    const roll = r(),
      shape = rc >= 7 && roll < 0.4 ? 'hollow' : rc >= 5 && roll < 0.72 ? 'tunnel' : roll < 0.88 ? 'pocked' : 'solid',
      cuts = [];
    if (shape === 'tunnel')
      for (let i = 0, n = 1 + (r() < 0.45 ? 1 : 0); i < n; i++) {
        const d = new T.Vector3(R(-1, 1), R(-0.4, 0.4), R(-1, 1)).normalize(),
          o = new T.Vector3(R(-1, 1), R(-1, 1), R(-1, 1)).multiplyScalar(rc * 0.2);
        cuts.push({ k: 'cyl', o, d, r: R(2.8, 3.4) });
      }
    if (shape === 'hollow') {
      cuts.push({ k: 'ball', o: new T.Vector3(), r: rc - 2.2 });
      for (let i = 0, n = 2 + Math.floor(r() * 2); i < n; i++)
        cuts.push({
          k: 'ball',
          o: new T.Vector3(R(-1, 1), R(-0.5, 0.5), R(-1, 1)).normalize().multiplyScalar(rc),
          r: R(3.2, 4),
        });
    }
    if (shape === 'pocked')
      for (let i = 0, n = 3 + Math.floor(r() * 4); i < n; i++)
        cuts.push({
          k: 'ball',
          o: new T.Vector3(R(-1, 1), R(-1, 1), R(-1, 1)).normalize().multiplyScalar(rc * R(0.85, 1.1)),
          r: R(1.2, Math.max(1.6, rc * 0.35)),
        });
    const cut = (x, y, z) => {
      for (const q of cuts) {
        if (q.k === 'ball') {
          if ((x - q.o.x) ** 2 + (y - q.o.y) ** 2 + (z - q.o.z) ** 2 <= q.r * q.r) return true;
        } else {
          const px = x - q.o.x,
            py = y - q.o.y,
            pz = z - q.o.z,
            t = px * q.d.x + py * q.d.y + pz * q.d.z;
          if (px * px + py * py + pz * pz - t * t <= q.r * q.r) return true;
        }
      }
      return false;
    };
    const vox = [],
      m = 2 * Math.min(62, Math.ceil(rc * 1.6 * Math.max(...st)) + 1);
    for (let X = -m; X <= m; X++)
      for (let Y = -m; Y <= m; Y++)
        for (let Z = -m; Z <= m; Z++) {
          const x = X / 2,
            y = Y / 2,
            z = Z / 2,
            ux = x / st[0],
            uy = y / st[1],
            uz = z / st[2];
          let inside = false;
          for (const L of lobes)
            if ((ux - L[0]) ** 2 + (uy - L[1]) ** 2 + (uz - L[2]) ** 2 <= L[3] * L[3]) {
              inside = true;
              break;
            }
          if (inside && !cut(ux, uy, uz)) vox.push(X, Y, Z, 0);
        }
    return { vox, shape };
  }
  function genArena(seed) {
    const r = rng(seed),
      R = (a, b) => a + r() * (b - a),
      hulk = arenaHulk(),
      rocks = [];
    const mk = (c, list, tint, shape) => {
      const { vox, idx } = packVox(list);
      const a = { id: rocks.length, c, vox, idx, n: vox.length / 4, tint, r: 0, r0: 0, shape, arena: true };
      astRadius(a, null);
      a.r0 = a.r;
      rocks.push(a);
      return a;
    };
    const ok = (c, rad) => {
      const tw = new T.Vector3(-c.x, c.y, -c.z);
      if (c.distanceTo(tw) < 2 * rad + 35) return false;
      for (const p of [c, tw]) {
        if (Math.abs(p.z) > 430 && Math.hypot(p.x, p.y) < 260) return false;
        if (Math.hypot(p.x, p.z) < RING.R + RING.r + rad + 30 && Math.abs(p.y) < RING.r + rad + 30) return false;
        for (const b of BEACONS)
          if (Math.hypot(p.x - b.p[0], p.y - b.p[1], p.z - b.p[2]) < rad + BEACON_R + 25) return false;
        if (segDist(hulk.seg[0], hulk.seg[1], p) < hulk.hr + rad + 40) return false;
        for (const a of rocks) if (a.c.distanceTo(p) < a.r0 + rad + 35) return false;
        if (p.length() + rad > ARENA - 40) return false;
      }
      return true;
    };
    let tries = 0;
    while (rocks.length < 32 && tries++ < 4000) {
      const sz = r(),
        rc = sz < 0.2 ? R(2.2, 3.6) : sz > 0.72 ? R(7, 10.5) : R(4, 6.8),
        rad = (rc * 1.55 + 1) * AST_C;
      const c = new T.Vector3(R(-1, 1), R(-0.7, 0.7), R(-1, 1)).normalize().multiplyScalar(R(120, 920));
      if (!ok(c, rad)) continue;
      const { vox, shape } = arenaRock(r, R, rc),
        tint = Math.floor(r() * 4);
      if (vox.length < 192) continue;
      const tw = [];
      for (let i = 0; i < vox.length; i += 4) tw.push(-vox[i], vox[i + 1], -vox[i + 2], 0);
      mk(c, vox, tint, shape);
      mk(new T.Vector3(-c.x, c.y, -c.z), tw, tint, shape);
    }
    rocks.push(hulk);
    return rocks;
  }
  // ---------- hacking: route power from the source (left edge) to data nodes by rotating pipe tiles. Not timing based (fair on any ping).
  // Each connected node extracts one loot stack. Higher Hacking levels scramble fewer tiles; containers are bigger and more scrambled.
  const HACK_R = 45,
    HACK_FAIL = { wreck: 0.3, cont: 0.4 };
  const rot4 = (m, k) => {
    k &= 3;
    return ((m << k) | (m >> (4 - k))) & 15;
  }; // N=1 E=2 S=4 W=8, clockwise
  function hackSpec(cont, lvl) {
    const L = clamp(lvl || 1, 1, SKILL_MAX);
    return {
      w: cont ? 6 : 5,
      h: cont ? 6 : 5,
      frac: (cont ? 0.82 : 0.66) * (1 - L * 0.008),
      time: (cont ? 80 : 55) + L * 0.25,
    };
  }
  function hackGen(seed, cont, lvl, nodes) {
    const sp = hackSpec(cont, lvl),
      W = sp.w,
      H = sp.h,
      r = rng(seed >>> 0),
      N = W * H,
      m = new Array(N).fill(0),
      src = (H >> 1) * W;
    // random spanning tree (randomized Prim): lots of dead ends to hide nodes in
    const inT = new Array(N).fill(false),
      front = [];
    const add = i => {
      inT[i] = true;
      const x = i % W,
        y = (i / W) | 0;
      for (const [dx, dy, b, o] of [
        [0, -1, 1, 4],
        [1, 0, 2, 8],
        [0, 1, 4, 1],
        [-1, 0, 8, 2],
      ]) {
        const nx = x + dx,
          ny = y + dy;
        if (nx < 0 || ny < 0 || nx >= W || ny >= H) continue;
        const j = ny * W + nx;
        if (!inT[j]) front.push([i, j, b, o]);
      }
    };
    add(src);
    while (front.length) {
      const k = Math.floor(r() * front.length),
        [i, j, b, o] = front[k];
      front.splice(k, 1);
      if (inT[j]) continue;
      m[i] |= b;
      m[j] |= o;
      add(j);
    }
    m[src] |= 8; // the source takes power from the left edge
    const leaves = [];
    for (let i = 0; i < N; i++) if (i !== src && [1, 2, 4, 8].filter(b => m[i] & b).length === 1) leaves.push(i);
    for (let i = leaves.length - 1; i > 0; i--) {
      const j = Math.floor(r() * (i + 1));
      [leaves[i], leaves[j]] = [leaves[j], leaves[i]];
    }
    const nodeCells = leaves.slice(0, Math.max(1, Math.min(nodes, leaves.length)));
    // scramble: a share of tiles start rotated (never the source)
    const rot = new Array(N).fill(0),
      order = [...Array(N).keys()].filter(i => i !== src);
    for (let i = order.length - 1; i > 0; i--) {
      const j = Math.floor(r() * (i + 1));
      [order[i], order[j]] = [order[j], order[i]];
    }
    const k = Math.round(sp.frac * N);
    for (let i = 0; i < k; i++) rot[order[i]] = 1 + Math.floor(r() * 3);
    return { w: W, h: H, m, rot, src, nodes: nodeCells, time: sp.time };
  }
  // which nodes are powered, given the player's extra clicks (rotations) per tile
  function hackEval(pz, clicks, seenOut) {
    const W = pz.w,
      H = pz.h,
      N = W * H,
      eff = i => rot4(pz.m[i], pz.rot[i] + ((clicks && clicks[i]) | 0)),
      seen = seenOut || new Array(N).fill(false),
      st = [pz.src];
    if (!(eff(pz.src) & 8)) return [];
    seen[pz.src] = true;
    while (st.length) {
      const i = st.pop(),
        x = i % W,
        y = (i / W) | 0,
        e = eff(i);
      for (const [dx, dy, b, o] of [
        [0, -1, 1, 4],
        [1, 0, 2, 8],
        [0, 1, 4, 1],
        [-1, 0, 8, 2],
      ]) {
        if (!(e & b)) continue;
        const nx = x + dx,
          ny = y + dy;
        if (nx < 0 || ny < 0 || nx >= W || ny >= H) continue;
        const j = ny * W + nx;
        if (seen[j] || !(eff(j) & o)) continue;
        seen[j] = true;
        st.push(j);
      }
    }
    return pz.nodes.map((c, i) => (seen[c] ? i : -1)).filter(i => i >= 0);
  }
  // which node each loot stack sits on (more stacks than nodes: they share)
  const hackNodeOf = (pz, stack) => stack % pz.nodes.length;
  // collision sphere of what's left of an asteroid
  function astRadius(a, gone) {
    let m = 0;
    for (let i = 0; i < a.n; i++) {
      if (gone && gone.has(i)) continue;
      const x = a.vox[i * 4],
        y = a.vox[i * 4 + 1],
        z = a.vox[i * 4 + 2],
        d = x * x + y * y + z * z;
      if (d > m) m = d;
    }
    a.r = a.n - (gone ? gone.size : 0) > 0 ? (Math.sqrt(m) + 0.6) * AST_V : 0;
    return a.r;
  }
  // first un-mined cube a ray hits within range: {a, vi, t (metres), ore}
  function rayVoxel(field, mined, o, d, range) {
    let best = null;
    for (const a of field) {
      if (!a.r) continue;
      _d.subVectors(a.c, o);
      const t = _d.dot(d);
      if (t < -a.r || t > range + a.r) continue;
      if (_d.lengthSq() - t * t > a.r * a.r) continue;
      const g = mined && mined.get(a.id),
        h = ddaAst(a, g, o, d, best ? best.t : range) || nearRay(a, g, o, d, best ? best.t : range);
      if (h && (!best || h.t < best.t)) best = h;
    }
    return best;
  }
  // the beam has a little width: when the exact line misses, take the first cube within BEAM_W of it
  const BEAM_W = 3.2 * AST_V;
  function nearRay(a, gone, o, d, range) {
    let best = null,
      bt = range;
    const ox = o.x - a.c.x,
      oy = o.y - a.c.y,
      oz = o.z - a.c.z;
    for (let i = 0; i < a.n; i++) {
      if (gone && gone.has(i)) continue;
      const wx = a.vox[i * 4] * AST_V - ox,
        wy = a.vox[i * 4 + 1] * AST_V - oy,
        wz = a.vox[i * 4 + 2] * AST_V - oz,
        t = wx * d.x + wy * d.y + wz * d.z;
      if (t < 0 || t > bt) continue;
      if (wx * wx + wy * wy + wz * wz - t * t < BEAM_W * BEAM_W) {
        bt = t;
        best = i;
      }
    }
    return best === null ? null : { a, vi: best, t: bt, ore: a.vox[best * 4 + 3] };
  }
  function ddaAst(a, gone, o, d, range) {
    const px = (o.x - a.c.x) / AST_V,
      py = (o.y - a.c.y) / AST_V,
      pz = (o.z - a.c.z) / AST_V,
      maxT = range / AST_V;
    let ix = Math.round(px),
      iy = Math.round(py),
      iz = Math.round(pz);
    const sx = d.x >= 0 ? 1 : -1,
      sy = d.y >= 0 ? 1 : -1,
      sz = d.z >= 0 ? 1 : -1;
    const dx = Math.abs(1 / (d.x || 1e-9)),
      dy = Math.abs(1 / (d.y || 1e-9)),
      dz = Math.abs(1 / (d.z || 1e-9));
    let tx = (sx > 0 ? ix + 0.5 - px : px - (ix - 0.5)) * dx,
      ty = (sy > 0 ? iy + 0.5 - py : py - (iy - 0.5)) * dy,
      tz = (sz > 0 ? iz + 0.5 - pz : pz - (iz - 0.5)) * dz,
      t = 0;
    for (let n = 0; n < 960 && t <= maxT; n++) {
      if (ix > -128 && ix < 127 && iy > -128 && iy < 127 && iz > -128 && iz < 127) {
        const vi = a.idx.get(vkey(ix, iy, iz));
        if (vi !== undefined && !(gone && gone.has(vi))) return { a, vi, t: t * AST_V, ore: a.vox[vi * 4 + 3] };
      }
      if (tx < ty && tx < tz) {
        ix += sx;
        t = tx;
        tx += dx;
      } else if (ty < tz) {
        iy += sy;
        t = ty;
        ty += dy;
      } else {
        iz += sz;
        t = tz;
        tz += dz;
      }
    }
    return null;
  }
  // The first span gives the force at the hull, including when the line bends around rock.
  function winchLoad(fish) {
    if (fish?.ph !== 'reel' || !fish.rope || fish.rope.length < 2 || !(fish.tn > 0)) return null;
    const pull = new T.Vector3().subVectors(fish.rope[1], fish.rope[0]);
    if (pull.lengthSq() < 0.0001) return null;
    return pull
      .normalize()
      .multiplyScalar(clamp(fish.tn, 0, 1))
      .toArray();
  }
  const THROTTLE_STOP_SPEED = 10;
  const THROTTLE_STOP_FLAG = 512;
  function fly(s, dt, c, gravityWorld = null) {
    s.boostCooldown = Math.max(0, (s.boostCooldown || 0) - dt);
    if (s.hub) {
      s.boostE = 1;
      s.boostCooldown = 0;
    } else if (s.free <= 0 && s.boostE <= 0 && !s.boostCooldown) s.boostCooldown = BOOST_RECOVERY;
    if (c.engineOff !== undefined) s.engineOff = !!c.engineOff;
    if (c.gearDown !== undefined) s.gearDown = !!c.gearDown;
    s.gravity = gravityKick(s.pos, s.vel, dt, gravityWorld);
    // Only a gravity-assisted coast can arm carry. Never restore old velocity
    // after an impact or gravity loss. The current vector is the entire budget.
    if (
      !SECTORS[gravityWorld?.sector]?.gravity ||
      s.hub ||
      s.winchLoad ||
      s.sgT > 0 ||
      s.rmT > 0 ||
      s.thT > 0 ||
      s.dashT > 0
    )
      s.gravityCarry = false;
    else if (s.engineOff && s.vel.lengthSq() > s.st.spd ** 2 && s.vel.dot(s.gravity) > 0) s.gravityCarry = true;
    else if (!s.engineOff && (c.brake || c.throttleStop || s.thr < 0)) s.gravityCarry = false;
    const handling = s.mount ? mountHandling(s.lo.hull, s.mount, s.cargoUnits) : null;
    if (s.mount && s.winchLoad) {
      _gd.fromArray(s.winchLoad);
      s.vel.addScaledVector(_gd, dt * 4 * handling.brake);
      const arm = winchOffset(s.lo.hull, s.mount) / s.r;
      if (arm) {
        _gd.applyQuaternion(_q.copy(s.q).invert());
        _e.set(0, -arm * _gd.z * dt * 0.85 * handling.turn, arm * _gd.y * dt * 0.85 * handling.turn);
        s.q.multiply(_q.setFromEuler(_e)).normalize();
      }
    }
    let dock = null;
    if (s.hub) {
      // Browser prediction passes its server-adjusted clock here; the server
      // falls back to its own wall clock. Art, collision and docking then use
      // the same disc phase even when the pilot's computer clock is skewed.
      const hubSeconds = Number.isFinite(gravityWorld?.hubSeconds) ? gravityWorld.hubSeconds : hubClockSeconds();
      if (s.park > 0 && Number.isInteger(s.dockDiscIdx) && s.dockDiscIdx >= 0 && s.dockDiscIdx < HUB_DISC_COUNT) {
        const d = hubDiscPos(s.dockDiscIdx, hubSeconds);
        const v = hubDiscVel(s.dockDiscIdx, hubSeconds);
        dock = { index: s.dockDiscIdx, x: d.x, y: d.y, z: d.z, vx: v.x, vy: v.y, vz: v.z };
      } else {
        const found = hubDockInfo(s.pos, hubSeconds);
        if (found) {
          const d = hubDiscPos(found.index, hubSeconds);
          dock = { ...found, x: d.x, z: d.z };
        }
      }
    }
    const relVx = dock ? s.vel.x - dock.vx : s.vel.x,
      relVy = dock ? s.vel.y - dock.vy : s.vel.y,
      relVz = dock ? s.vel.z - dock.vz : s.vel.z;
    const relSpeedSq = relVx * relVx + relVy * relVy + relVz * relVz;
    if (s.hub && s.gearDown && dock !== null && dockAligned(s.q) && (s.park > 0 || relSpeedSq < HUB_DOCK.speed ** 2)) {
      if (!s.park || s.dockDiscIdx !== dock.index) {
        if (!s.park) s.hp = s.st.hp;
        s.dockDiscIdx = dock.index;
        let ox = s.pos.x - dock.x,
          oz = s.pos.z - dock.z;
        const orad = Math.hypot(ox, oz);
        const maxR = HUB_DOCK.outer - 6;
        if (orad > maxR && orad > 1e-6) {
          ox = (ox / orad) * maxR;
          oz = (oz / orad) * maxR;
        }
        s.dockOffX = ox;
        s.dockOffZ = oz;
      }
      s.park = 1;
      s.thr = 0;
      s.boosting = false;
      s.vel.set(dock.vx, dock.vy, dock.vz);
      s.av.set(0, 0, 0);
      fwdOf(s, _t);
      _t.y = 0;
      _m.lookAt(_v.set(0, 0, 0), _t, _up);
      const settle = 1 - Math.exp(-dt * 4);
      s.q.slerp(_q.setFromRotationMatrix(_m), settle);
      s.pos.x = dock.x + s.dockOffX;
      s.pos.z = dock.z + s.dockOffZ;
      s.pos.y = lerp(s.pos.y, dock.y + landingHeight(s.lo), settle);
      return;
    }
    if (s.park && !s.gearDown && !s.engineOff) {
      s.pos.y += 8;
      s.vel.set(dock ? dock.vx : 0, (dock ? dock.vy : 0) + 8, dock ? dock.vz : 0);
    }
    s.park = 0;
    s.dockDiscIdx = -1;
    if (s.engineOff) {
      s.thr = 0;
      s.boosting = false;
      s.av.multiplyScalar(Math.exp(-dt * 6));
      s.boostE = Math.min(1, s.boostE + dt * 0.13);
      s.pos.addScaledVector(s.vel, dt);
      return;
    }
    const st = s.st,
      k = 1 - Math.exp(-dt * 8),
      sg = s.sgT > 0,
      rm = s.rmT > 0,
      th = s.thT > 0,
      turn = st.turn * (s.boosting ? 0.85 : 1) * (sg ? SG_TURN : 1) * (rm ? RM_TURN : 1) * (handling?.turn ?? 1),
      sm = (sg ? SG_SPD : 1) * (s.actT > 0 && s.lo.hull === 'harpoon' ? TH_SELF : 1);
    s.av.x = lerp(s.av.x, c.pitch * turn, k);
    s.av.y = lerp(s.av.y, c.yaw * turn, k);
    s.av.z = lerp(s.av.z, c.roll * turn * 1.4, k);
    _e.set(s.av.x * dt, s.av.y * dt, s.av.z * dt);
    _q.setFromEuler(_e);
    s.q.multiply(_q).normalize();
    // Brakes remove speed at a steady rate without changing the direction of drift.
    // Integrate the stopping portion of the step exactly; never reverse or creep.
    if (c.brake && !(s.dashT > 0) && !rm) {
      s.thr = 0;
      s.boosting = false;
      s.boostE = Math.min(1, s.boostE + dt * 0.13);
      const speed = s.vel.length();
      if (speed > 0) {
        const decel = st.spd * BRAKE_RATE * (handling?.brake ?? 1),
          t = Math.min(dt, speed / decel);
        s.pos.addScaledVector(s.vel, t - (0.5 * decel * t * t) / speed);
        s.vel.multiplyScalar(Math.max(0, speed - decel * dt) / speed);
      }
      return;
    }
    s.boosting =
      !c.brake &&
      !sg &&
      !rm &&
      !th &&
      (s.dashT > 0 || (c.boost && (s.free > 0 || (s.boostE > 0.02 && s.boostCooldown <= 0)) && s.thr > 0));
    let spd = st.spd * s.thr * sm;
    if (rm) spd = st.spd * RM_X;
    else if (s.dashT > 0 && !th) spd = st.spd * DASH_X;
    else if (s.boosting) {
      spd = st.spd * 1.65;
      if (!s.hub && s.free <= 0) {
        s.boostE = Math.max(0, s.boostE - dt * 0.3);
        if (s.boostE <= 0.02) {
          s.boostE = 0;
          s.boostCooldown = BOOST_RECOVERY;
        }
      }
    } else s.boostE = Math.min(1, s.boostE + dt * 0.13);
    if (th) spd = Math.min(spd, st.spd * TH_CAP);
    fwdOf(s, _gv);
    _gd.set(1, 0, 0).applyQuaternion(s.q);
    _t.copy(_gv)
      .multiplyScalar(spd)
      .addScaledVector(_gd, c.strafe * st.spd * THRUST * sm);
    if (c.lift) {
      _gd.set(0, 1, 0).applyQuaternion(s.q);
      _t.addScaledVector(_gd, c.lift * st.spd * THRUST * sm);
    }
    if (th && s.thBy && s.thBy.pos) {
      _gd.subVectors(s.thBy.pos, s.pos);
      const L = _gd.length();
      if (L > 1) _t.addScaledVector(_gd, TH_PULL / L);
    } // Dash and ramming keep their existing committed movement.
    // Cancel only low longitudinal motion on a neutral-stop command.
    if (c.throttleStop && s.thr === 0 && !rm && !th && !(s.dashT > 0) && !s.winchLoad) {
      const forwardSpeed = s.vel.dot(_gv);
      if (Math.abs(forwardSpeed) < THROTTLE_STOP_SPEED) {
        s.vel.addScaledVector(_gv, -forwardSpeed);
        if (s.vel.lengthSq() < 1e-16) s.vel.set(0, 0, 0);
      }
    }
    const response = 1 - Math.exp(-dt * (c.brake ? ACCEL * 3 : rm ? ACCEL * 1.6 : ACCEL));
    if (s.gravityCarry) {
      const speed = s.vel.length();
      // Neutral holds the trajectory. Thrust can steer without the normal
      // assist dragging an overspeed ship back down to the throttle setting.
      if (speed < THROTTLE_STOP_SPEED || s.vel.dot(_t) >= s.vel.lengthSq()) s.gravityCarry = false;
      else {
        if (_t.lengthSq() > 0) s.vel.lerp(_t, response).setLength(speed);
        s.pos.addScaledVector(s.vel, dt);
        return;
      }
    }
    s.vel.lerp(_t, response);
    s.pos.addScaledVector(s.vel, dt);
  }
  function leadPt(s, t, spd, out, k = 1) {
    _r.subVectors(t.pos, s.pos);
    _rv.subVectors(t.vel, s.vel);
    const a = _rv.dot(_rv) - spd * spd,
      b = 2 * _r.dot(_rv),
      c = _r.dot(_r),
      disc = b * b - 4 * a * c;
    let tt = Math.sqrt(c) / spd;
    if (Math.abs(a) > 1e-6 && disc >= 0) {
      const sq = Math.sqrt(disc),
        t1 = (-b - sq) / (2 * a),
        t2 = (-b + sq) / (2 * a),
        m = Math.min(t1 > 0 ? t1 : 1e9, t2 > 0 ? t2 : 1e9);
      if (m < 1e9) tt = m;
    }
    return out.copy(t.pos).addScaledVector(_rv, tt * k);
  }
  function segDist(a, b, c) {
    _o.subVectors(b, a);
    const l = _o.lengthSq();
    const t = l ? clamp(_n.subVectors(c, a).dot(_o) / l, 0, 1) : 0;
    return _n.copy(a).addScaledVector(_o, t).distanceTo(c);
  }
  function torusD(p, n) {
    const rad = Math.hypot(p.x, p.z) || 1e-6,
      qx = rad - RING.R,
      qy = p.y,
      d = Math.hypot(qx, qy) || 1e-6;
    if (n) n.set(((p.x / rad) * qx) / d, qy / d, ((p.z / rad) * qx) / d);
    return d;
  }
  // ---------- voxel bodies (sector asteroids, derelict hulks): ships and bolts meet the actual cubes, so tunnels and hollow rocks can be flown
  // gone: the asteroid's mined cubes (a Map or Set of cube indices), or null
  function voxSolid(a, gone, x, y, z) {
    const vi = a.idx.get(vkey(x, y, z));
    return vi !== undefined && !(gone && gone.has(vi));
  }
  const goneOf = (a, mined) => (a.hulk || !mined ? null : mined.get(a.id) || null);
  // does the segment q->p (or just point p) touch the world? bolts are tested along their whole step so thin walls can't be skipped
  function hitsWorld(p, rocks, mined, q) {
    for (const a of rocks) {
      if (a.hubShape) {
        const start = q || p,
          n = Math.max(1, Math.ceil(start.distanceTo(p) / 4));
        for (let i = 0; i <= n; i++) {
          _v.lerpVectors(start, p, i / n);
          if (hubShapeD(_v, a.hubShape) < 0) return true;
        }
        continue;
      }
      if (a.hubHalo) {
        const start = q || p,
          n = Math.max(1, Math.ceil(start.distanceTo(p) / 4));
        for (let i = 0; i <= n; i++) {
          _v.lerpVectors(start, p, i / n);
          if (hubHaloD(_v) < HUB_HALO.tube) return true;
        }
        continue;
      }
      if (a.hubBox) {
        if (hubBoxHit(p, q, a)) return true;
        continue;
      }
      if (!a.idx) {
        if (p.distanceToSquared(a.c) < a.r * a.r) return true;
        continue;
      }
      if (!a.r) continue;
      const A = q || p,
        dx = p.x - A.x,
        dy = p.y - A.y,
        dz = p.z - A.z,
        len = Math.sqrt(dx * dx + dy * dy + dz * dz);
      // skip bodies the segment passes far from
      let t = len ? ((a.c.x - A.x) * dx + (a.c.y - A.y) * dy + (a.c.z - A.z) * dz) / (len * len) : 0;
      t = clamp(t, 0, 1);
      const cx = A.x + dx * t - a.c.x,
        cy = A.y + dy * t - a.c.y,
        cz = A.z + dz * t - a.c.z;
      if (cx * cx + cy * cy + cz * cz > a.r * a.r) continue;
      let k0 = 0,
        k1 = 1;
      if (len > a.r) {
        const ox = A.x - a.c.x,
          oy = A.y - a.c.y,
          oz = A.z - a.c.z,
          bq = (ox * dx + oy * dy + oz * dz) / len,
          cq = ox * ox + oy * oy + oz * oz - a.r * a.r,
          h = bq * bq - cq;
        if (h < 0) continue;
        const sh = Math.sqrt(h);
        k0 = clamp((-bq - sh) / len, 0, 1);
        k1 = clamp((-bq + sh) / len, 0, 1);
      }
      const g = goneOf(a, mined),
        n = Math.max(1, Math.ceil((len * (k1 - k0)) / (AST_V * 0.5)));
      for (let i = 0; i <= n; i++) {
        const k = k0 + ((k1 - k0) * i) / n,
          x = Math.round((A.x + dx * k - a.c.x) / AST_V),
          y = Math.round((A.y + dy * k - a.c.y) / AST_V),
          z = Math.round((A.z + dz * k - a.c.z) / AST_V);
        if (voxSolid(a, g, x, y, z)) return true;
      }
    }
    return torusD(p) < RING.r;
  }
  // push a ship out of a voxel body: find the cube it sinks deepest into and move it out along that cube's face (a few passes for corners)
  function voxPush(s, a, g, bump2) {
    const V = AST_V,
      rv = s.r / V;
    for (let it = 0; it < 3; it++) {
      const lx = (s.pos.x - a.c.x) / V,
        ly = (s.pos.y - a.c.y) / V,
        lz = (s.pos.z - a.c.z) / V;
      let best = 0,
        nx = 0,
        ny = 0,
        nz = 0;
      for (let x = Math.floor(lx - rv - 0.5); x <= Math.ceil(lx + rv + 0.5); x++)
        for (let y = Math.floor(ly - rv - 0.5); y <= Math.ceil(ly + rv + 0.5); y++)
          for (let z = Math.floor(lz - rv - 0.5); z <= Math.ceil(lz + rv + 0.5); z++) {
            if (!voxSolid(a, g, x, y, z)) continue;
            const dx = lx - clamp(lx, x - 0.5, x + 0.5),
              dy = ly - clamp(ly, y - 0.5, y + 0.5),
              dz = lz - clamp(lz, z - 0.5, z + 0.5),
              d2 = dx * dx + dy * dy + dz * dz;
            if (d2 >= rv * rv) continue;
            let d = Math.sqrt(d2),
              ux,
              uy,
              uz,
              pen;
            if (d > 1e-6) {
              ux = dx / d;
              uy = dy / d;
              uz = dz / d;
              pen = rv - d;
            } else {
              const ex = lx - x,
                ey = ly - y,
                ez = lz - z,
                ax = Math.abs(ex),
                ay = Math.abs(ey),
                az = Math.abs(ez);
              // centre inside the cube: leave through the nearest face
              ux = ax >= ay && ax >= az ? Math.sign(ex) || 1 : 0;
              uy = ux ? 0 : ay >= az ? Math.sign(ey) || 1 : 0;
              uz = ux || uy ? 0 : Math.sign(ez) || 1;
              pen = rv + 0.5 - Math.max(ax, ay, az);
            }
            if (pen > best) {
              best = pen;
              nx = ux;
              ny = uy;
              nz = uz;
            }
          }
      if (!best) return;
      _n.set(nx, ny, nz);
      bump2(_n, best * V);
    }
  }
  function hitsWorldPt(p, rocks, mined) {
    return hitsWorld(p, rocks, mined, null);
  }
  // pushes a ship out of rocks, the ring and the arena edge; onCrash(amount) for hard hits
  function collide(s, rocks, onCrash, bound = ARENA, mined = null) {
    const hit = n => {
        const vn = s.vel.dot(n);
        if (vn < 0) {
          s.vel.addScaledVector(n, -vn * 1.5);
          if (-vn > 25) onCrash(-vn * 2.2);
        }
      },
      bump = (n, c, m) => {
        s.pos.copy(c).addScaledVector(n, m);
        hit(n);
      },
      bump2 = (n, d) => {
        s.pos.addScaledVector(n, d);
        hit(n);
      };
    for (const a of rocks) {
      const m = a.r + s.r,
        dd = s.pos.distanceToSquared(a.c);
      if (dd >= m * m) continue;
      if (a.hubShape) {
        const d = hubShapeD(s.pos, a.hubShape, _n),
          r = a.hubShape === 'ring' && s.park && s.gearDown && _n.y > 0.99 ? Math.min(s.r, landingHeight(s.lo)) : s.r;
        if (d < r) bump2(_n, r - d);
        continue;
      }
      if (a.hubHalo) {
        const d = hubHaloD(s.pos, _n),
          m = HUB_HALO.tube + s.r;
        if (d < m) bump2(_n, m - d);
        continue;
      }
      if (a.hubBox) {
        hubBoxPush(s, a, bump2);
        continue;
      }
      if (a.idx) {
        voxPush(s, a, goneOf(a, mined), bump2);
        continue;
      }
      const d = Math.sqrt(dd) || 1;
      _n.subVectors(s.pos, a.c).divideScalar(d);
      bump(_n, a.c, m);
    }
    const td = torusD(s.pos, _n),
      m = RING.r + s.r;
    // The greenhouse has a clear tractor approach, not the standard central torus.
    if (!s.privateGarden && td < m) {
      s.pos.addScaledVector(_n, m - td);
      const vn = s.vel.dot(_n);
      if (vn < 0) {
        s.vel.addScaledVector(_n, -vn * 1.5);
        if (-vn > 25) onCrash(-vn * 2.2);
      }
    }
    const L = s.pos.length();
    if (L > bound) {
      s.vel.addScaledVector(_n.copy(s.pos).divideScalar(L), -(L - bound) * 0.08);
      if (L > bound + 150) s.pos.multiplyScalar((bound + 150) / L);
    }
  }

  // AI pilots. M = {ships, rocks, t, fire(b,dir)}
  // bot roles: i = flanker (interceptor, recon), f = dogfighter (fighter, engineer), l = long range (lancer), h = healer (frigate)
  const ROLE = {
    interceptor: 'i',
    recon: 'i',
    fighter: 'f',
    engineer: 'f',
    lancer: 'l',
    frigate: 'h',
    harpoon: 'f',
    mirage: 'i',
    aegis: 'h',
    prism: 'f',
    sapper: 'f',
    breaker: 'f',
    breacher: 'f',
    anchor: 'i',
    oracle: 'h',
    furnace: 'f',
  };
  function chooseTgt(b, ships) {
    let best = null,
      bs = 1e9;
    fwdOf(b, _f);
    for (const e of ships) {
      if (!targetable(e) || e.team === b.team || (e.decoy && b.ai.gh && b.ai.gh.has(e.id))) continue;
      _d.subVectors(e.pos, b.pos);
      const dist = _d.length(),
        ang = 1 - _f.dot(_d.divideScalar(dist || 1));
      let sc = dist * (1 + ang * 0.8) * (0.85 + Math.random() * 0.3);
      let n = 0;
      for (const o of ships) if (o !== b && o.team === b.team && o.tgt === e) n++;
      sc *= 1 + 0.35 * n;
      const role = ROLE[b.lo.hull],
        frac = (e.hp + e.sh) / (e.st.hp + e.st.sh);
      if (role === 'i') {
        if (e.lo.hull === 'frigate') sc *= 0.55;
        if (frac < 0.4) sc *= 0.7;
      } // hunt healers and stragglers
      else if (role === 'f') {
        if (e.tgt && e.tgt.team === b.team && e.tgt.lo.hull === 'frigate') sc *= 0.6;
        if (frac < 0.4) sc *= 0.8;
      } // peel for our frigate
      else if (role === 'l') {
        if (dist > 900) sc *= 3;
        else if (dist > 300) sc *= 0.8;
      } // lancers like range
      else if (dist > 600) sc *= 3; // frigates don't chase
      if (sc < bs) {
        bs = sc;
        best = e;
      }
    }
    return best;
  }
  const BOT_EASE = 0.7,
    BOT_TURN = 0.82;
  function botThink(b, dt, M) {
    const ai = b.ai,
      sk = b.skill * BOT_EASE,
      R = (x, y) => x + Math.random() * (y - x),
      c = { yaw: 0, pitch: 0, roll: 0, strafe: 0, lift: 0, boost: false, fire: false, aim: null };
    fwdOf(b, _f);
    _w.set(0, 0, 0);
    if (b.tgt && b.tgt.decoy) {
      ai.gT = (ai.gT || 0) + dt;
      if (ai.gT > 1.5) {
        (ai.gh || (ai.gh = new Set())).add(b.tgt.id);
        b.tgt = null;
        ai.t = 0;
        ai.gT = 0;
      }
    } else ai.gT = 0;
    ai.t -= dt;
    ai.m -= dt;
    if (ai.t <= 0 || !targetable(b.tgt)) {
      ai.t = R(1.2, 2.4) - sk * 0.6;
      const nt = chooseTgt(b, M.ships);
      fwdOf(b, _f);
      if (nt !== b.tgt) {
        b.tgt = nt;
        b.lockT = 0;
      }
    }
    const hurt = (b.hp + b.sh) / (b.st.hp + b.st.sh);
    if (ai.mode !== 'attack' && ai.m <= 0) ai.mode = 'attack';
    if (ai.mode === 'attack' && M.t - b.lastHit < 0.5 && hurt < 0.45 && Math.random() < dt * (1 + sk * 2)) {
      ai.mode = 'evade';
      ai.m = R(1.4, 2.6);
    }
    let t = b.tgt;
    const role = ROLE[b.lo.hull],
      engage = role === 'i' ? 260 : role === 'h' ? 420 : role === 'l' ? 620 : 480;
    const obj = M.obj ? M.obj(b) : null;
    if (obj && t && t.pos.distanceTo(b.pos) > engage && ai.mode === 'attack') t = null;
    if (obj && !t && ai.mode === 'attack') {
      _d.subVectors(obj, b.pos);
      const d = _d.length();
      if (d > BEACON_R * 0.6) {
        _w.copy(_d).normalize();
        c.boost = d > 350 && b.boostE > 0.5;
        b.thr = 1;
      } else {
        _w.crossVectors(_d, _up).normalize().addScaledVector(_d, 0.02).normalize();
        b.thr = 0.45;
      }
    }
    if (role === 'h' && ai.mode === 'attack' && !obj) {
      _c.set(0, 0, 0);
      let n = 0;
      for (const o of M.ships)
        if (o !== b && o.alive && o.team === b.team) {
          _c.add(o.pos);
          n++;
        }
      if (n) {
        _c.divideScalar(n);
        if (_c.distanceTo(b.pos) > 170) _w.subVectors(_c, b.pos).normalize();
      }
    }
    if (t) {
      leadPt(b, t, pspd(b, 0) * b.st.proj, _l, lerp(0.45, 1, sk));
      _d.subVectors(_l, b.pos);
      const dist = _d.length();
      if (ai.mode === 'attack') {
        if (_w.lengthSq() < 0.1 || dist < 480) _w.copy(_d).normalize();
        if (role === 'i' && dist > 220) {
          _t.crossVectors(_d, _up)
            .normalize()
            .multiplyScalar(ai.id > 4.5 ? 0.45 : -0.45);
          _w.add(_t).normalize();
        }
        if (dist < (b.r + t.r) * 4 + 18 && _f.dot(_d) > 0) {
          ai.mode = 'extend';
          ai.m = R(1.1, 1.9);
          ai.jink.set(R(-1, 1), R(-1, 1), R(-1, 1)).multiplyScalar(0.7).add(_f).normalize();
        }
        c.boost = dist > 520 && b.boostE > 0.5;
        b.thr = dist > 160 ? 1 : dist < 70 ? 0.45 : 0.8;
        if (role === 'l' && dist < 260 && dist > 90) b.thr = 0.55;
        ai.errT -= dt;
        if (ai.errT <= 0) {
          ai.errT = R(0.25, 0.5);
          ai.err.set(R(-1, 1), R(-1, 1), R(-1, 1)).multiplyScalar(lerp(0.07, 0.016, sk));
        }
        ai.pz = (ai.pz || 0) - dt;
        if (ai.pz <= 0) {
          ai.pz = R(0.7, 1.8);
          ai.hold = Math.random() < 0.32 - sk * 0.15;
        }
        _a.copy(_d).normalize().add(ai.err).normalize();
        const cone = Math.cos(0.1 + (1 - sk) * 0.05);
        ai.losT = (ai.losT || 0) - dt;
        if (ai.losT <= 0) {
          ai.losT = 0.3;
          ai.los = !hitsWorld(t.pos, M.rocks, M.mined || null, b.pos);
        }
        if (!ai.los) ai.hold = true;
        if (!ai.hold && dist < srange(b, 0) * 0.92 && _f.dot(_a) > cone && !(b.heat > 0.8 && sk > 0.45)) {
          c.fire = true;
          c.aim = _a.clone();
        }
        if (b.lo.wep2 !== b.lo.wep || !c.fire) {
          leadPt(b, t, pspd(b, 1), _l, lerp(0.45, 1, sk));
          _v.subVectors(_l, b.pos);
          const d2 = _v.length();
          _v.normalize().add(ai.err).normalize();
          if (!ai.hold && d2 < srange(b, 1) * 0.92 && _f.dot(_v) > cone && !(b.heat2 > 0.8 && sk > 0.45)) {
            c.fire2 = true;
            c.aim2 = _v.clone();
          }
        }
      }
    } else if (!obj) _w.set(0, 0, 0).sub(b.pos).normalize();
    if (ai.mode === 'extend') {
      _w.copy(ai.jink);
      c.boost = b.boostE > 0.2;
      b.thr = 1;
    }
    if (ai.mode === 'evade') {
      ai.jT -= dt;
      if (ai.jT <= 0) {
        ai.jT = R(0.4, 0.7);
        ai.jink.set(R(-1, 1), R(-1, 1), R(-1, 1)).normalize().add(_f).normalize();
      }
      _w.copy(ai.jink);
      c.boost = true;
      b.thr = 1;
      c.strafe = Math.sin(M.t * 3 + ai.id);
      c.lift = Math.cos(M.t * 2.3 + ai.id);
    }
    for (const a of M.rocks) {
      let ar = a.r;
      if (a.seg) {
        _c.copy(b.pos).addScaledVector(_f, Math.min(160, segDist(a.seg[0], a.seg[1], b.pos)));
        _o.subVectors(a.seg[1], a.seg[0]);
        const t = clamp(_n.subVectors(_c, a.seg[0]).dot(_o) / _o.lengthSq(), 0, 1);
        _o.multiplyScalar(t).add(a.seg[0]).sub(b.pos);
        ar = a.hr;
      } else _o.subVectors(a.c, b.pos);
      const along = _o.dot(_f),
        look = ar + 150;
      if (along < 0 || along > look) continue;
      _t.copy(_f).multiplyScalar(along).sub(_o);
      const lat = _t.length(),
        clr = ar + b.r + 16;
      if (lat < clr) {
        if (lat < 0.01) _t.set(0, 1, 0).applyQuaternion(b.q);
        _w.addScaledVector(_t.normalize(), 4 * (1 - lat / clr) * (1 - along / look));
      }
    }
    _o.copy(b.pos).addScaledVector(_f, 45);
    if (torusD(_o, _n) < RING.r + b.r + 20) _w.addScaledVector(_n, 2.5);
    const AB = M.bound || ARENA,
      L = b.pos.length();
    if (L > AB - 140) _w.addScaledVector(b.pos, -2 / L);
    for (const o of M.ships)
      if (o !== b && o.alive && o.team === b.team) {
        const d = o.pos.distanceTo(b.pos);
        if (d < 14) _w.addScaledVector(_d.subVectors(b.pos, o.pos).divideScalar(d || 1), 1.5);
      }
    // ships collide now: veer off anything on a collision course in the next second (better pilots react harder)
    for (const o of M.ships) {
      if (o === b || !o.alive) continue;
      _d.subVectors(o.pos, b.pos);
      if (_d.lengthSq() > 200 * 200) continue;
      _v.subVectors(b.vel, o.vel);
      const u2 = _v.lengthSq();
      if (u2 < 1) continue;
      const tca = _d.dot(_v) / u2;
      if (tca <= 0 || tca > 1) continue;
      _t.copy(_d).addScaledVector(_v, -tca).negate();
      const miss = _t.length(),
        clr = b.r + o.r + 8;
      if (miss >= clr) continue;
      if (miss < 0.01) _t.set(0, 1, 0).applyQuaternion(b.q);
      _w.addScaledVector(_t.normalize(), (2 + 3 * sk) * (1 - tca * 0.6));
    }
    if (_w.lengthSq() < 1e-4) _w.copy(_f);
    _w.normalize();
    _q.copy(b.q).invert();
    _d.copy(_w).applyQuaternion(_q);
    const yawE = Math.atan2(-_d.x, -_d.z),
      pitE = Math.atan2(_d.y, Math.hypot(_d.x, _d.z));
    c.yaw = clamp(yawE * 2.6, -1, 1);
    c.pitch = clamp(pitE * 2.6, -1, 1);
    _t.set(1, 0, 0).applyQuaternion(b.q);
    _o.set(0, 1, 0).applyQuaternion(b.q);
    const rollE = Math.atan2(_t.y, _o.y);
    c.roll = clamp(-(rollE - clamp(yawE * 0.8, -0.9, 0.9)) * 1.2, -1, 1);
    c.yaw *= BOT_TURN;
    c.pitch *= BOT_TURN;
    // skills: flare away incoming rockets, patch the hull when low, and use the hull's own skill when it fits
    c.sk = 0;
    if (b.cd && !b.passive) {
      const X = Math.random,
        cur = b.tgt;
      if (
        b.cd[0] <= 0 &&
        ((b.missileIn && X() < dt * (1.2 + sk * 5)) || (b.lockedN > 0 && hurt < 0.5 && X() < dt * sk * 0.6))
      )
        c.sk |= 1;
      if (b.cd[1] <= 0 && b.hp < b.st.hp * 0.45 && X() < dt * (0.4 + sk * 1.2)) c.sk |= 2;
      if (b.cd[2] <= 0) {
        const k = SHIPSKILL[b.lo.hull];
        if (
          k === 'dash' &&
          (ai.mode === 'evade' ||
            ai.mode === 'extend' ||
            (cur && ai.mode === 'attack' && cur.pos.distanceTo(b.pos) > 380)) &&
          X() < dt * (0.4 + sk)
        )
          c.sk |= 4;
        else if (k === 'overcharge' && c.fire && X() < dt * (0.3 + sk)) c.sk |= 4;
        else if (k === 'bulwark' && M.t - b.lastHit < 1 && hurt < 0.7 && X() < dt * (0.5 + sk)) c.sk |= 4;
        else if (
          k === 'cloak' &&
          !(b.ckT > 0) &&
          ((ai.mode === 'evade' && hurt < 0.5) ||
            (cur && ai.mode === 'attack' && cur.pos.distanceTo(b.pos) > 320 && cur.pos.distanceTo(b.pos) < 900)) &&
          X() < dt * (0.35 + sk)
        )
          c.sk |= 4;
        else if (
          k === 'deploy' &&
          ((cur && ai.mode === 'attack' && cur.pos.distanceTo(b.pos) < 420) ||
            (obj && obj.distanceTo(b.pos) < BEACON_R)) &&
          X() < dt * (0.4 + sk)
        )
          c.sk |= 4;
        else if (k === 'siege' && cur && ai.mode === 'attack') {
          const d = cur.pos.distanceTo(b.pos);
          if (
            d > 240 &&
            d < srange(b, 0) * 1.2 &&
            _f.dot(_d.subVectors(cur.pos, b.pos).divideScalar(d)) > 0.9 &&
            X() < dt * (0.5 + sk)
          )
            c.sk |= 4;
        } else if (k === 'tether' && cur && ai.mode === 'attack') {
          const d = cur.pos.distanceTo(b.pos);
          if (
            d < TH_R * 0.95 &&
            d > 60 &&
            _f.dot(_d.subVectors(cur.pos, b.pos).divideScalar(d)) > 0.985 &&
            cur.lo.hull !== 'frigate' &&
            ((cur.hp + cur.sh) / (cur.st.hp + cur.st.sh) < 0.45 || cur.vel.length() > 78) &&
            X() < dt * (0.6 + sk)
          )
            c.sk |= 4;
        } else if (
          k === 'phantom' &&
          (b.missileIn || b.lockedN > 0 || (M.t - b.lastHit < 0.5 && hurt < 0.55)) &&
          X() < dt * (0.6 + sk)
        )
          c.sk |= 4;
        else if (
          k === 'wall' &&
          cur &&
          ((M.t - b.lastHit < 0.6 && hurt < 0.8) || (obj && obj.distanceTo(b.pos) < BEACON_R)) &&
          cur.pos.distanceTo(b.pos) < 600 &&
          _f.dot(_d.subVectors(cur.pos, b.pos).normalize()) > 0.7 &&
          X() < dt * (0.5 + sk)
        )
          c.sk |= 4;
        else if (
          k === 'shift' &&
          c.fire &&
          cur &&
          cur.lo.shd !== 'adaptive' &&
          cur.sh > cur.st.sh * 0.4 &&
          X() < dt * (0.5 + sk)
        )
          c.sk |= 4;
        else if (
          k === 'mines' &&
          (ai.mode === 'evade' || ai.mode === 'extend' || (obj && obj.distanceTo(b.pos) < BEACON_R)) &&
          X() < dt * (0.4 + sk)
        )
          c.sk |= 4;
        else if (k === 'emp') {
          let n = 0;
          for (const o of M.ships)
            if (
              o.alive &&
              o.team !== b.team &&
              o.pos.distanceTo(b.pos) < EMP_R * 0.9 &&
              (o.sgT > 0 || o.bwT > 0 || o.ocT > 0 || o.ckT > 0 || o.actT > 0)
            )
              n++;
          if (n && X() < dt * (0.6 + sk)) c.sk |= 4;
        } else if (k === 'ram' && cur && ai.mode === 'attack') {
          const d = cur.pos.distanceTo(b.pos);
          if (
            d > 50 &&
            d < 170 &&
            _f.dot(_d.subVectors(cur.pos, b.pos).divideScalar(d)) > 0.96 &&
            X() < dt * (0.7 + sk)
          )
            c.sk |= 4;
        } else if (k === 'recall') {
          if (!(b.rcT > 0)) {
            if (cur && ai.mode === 'attack' && cur.pos.distanceTo(b.pos) < 600 && X() < dt * (0.4 + sk)) c.sk |= 4;
          } else if ((hurt < 0.35 || b.lockedN >= 2) && X() < dt * (1 + sk)) c.sk |= 4;
        } else if (k === 'scan') {
          let n = 0;
          for (const o of M.ships) if (o.alive && o.team !== b.team && o.pos.distanceTo(b.pos) < SC_R) n++;
          if ((n >= 2 || (n && M.t - b.lastHit < 1)) && X() < dt * (0.4 + sk)) c.sk |= 4;
        } else if (k === 'vent' && b.heat + b.heat2 >= 0.7) {
          let n = 0;
          for (const o of M.ships) if (o.alive && o.team !== b.team && o.pos.distanceTo(b.pos) < VT_R) n++;
          if (n && X() < dt * (1 + sk * 2)) c.sk |= 4;
        }
      }
    }
    return c;
  }
  const MUSIC_TRACKS = [
    { title: 'Enigma', src: '/music/enigma.wav' },
    { title: 'Stalled', src: '/music/stalled.wav' },
    { title: 'Fling', src: '/music/fling.mp3' },
    { title: 'Adrift', src: '/music/adrift.mp3' },
    { title: 'Docked', src: '/music/docked.mp3', docked: true },
  ];
  return {
    MUSIC_TRACKS,
    DEFAULT_MOUNT,
    mountLayout,
    mountHandling,
    winchOffset,
    winchLoad,
    peachHabitats,
    peachCastSite,
    targetable,
    THROTTLE_STOP_SPEED,
    THROTTLE_STOP_FLAG,
    BRAKE_RATE,
    BOOST_RECOVERY,
    fishHookWindow,
    fishAnchor,
    fishRope,
    fishRopeTick,
    fishRopeStats,
    fishRopePack,
    fishRopeLength,
    fishRopePoint,
    fishLineBlocked,
    FISH_CHAIN_RADIUS,
    FISH_ROPE_MAX,
    fishMove,
    FISH_HOOK_RADIUS,
    landingHeight,
    worldStats,
    worldPose,
    SKINS,
    hubShapeD,
    HUB_HALO,
    HUB_PARTS,
    HUB_DOCK,
    HUB_DISCS,
    greenhouseOrbit,
    movingGateCrossing,
    hubBodies,
    hubDiscPos,
    hubDiscVel,
    hubClockSeconds,
    syncHubDiscs,
    dockAligned,
    inHubDock,
    PROJECTS,
    genGasClouds,
    gasAt,
    fishTow,
    FISH_TOW_SPEED,
    FISH_CAST_TIME,
    FISH,
    FISH_KEYS,
    FISH_SELL,
    FISH_JUNK,
    FISH_WAIT,
    FISH_TIMEOUT,
    FISH_SNAP,
    FISH_XP,
    FISH_RAR,
    fishPrice,
    fishXP,
    fishMin,
    fishRoll,
    fishPull,
    fishReel,
    fishEase,
    fitsSlot,
    fitLo,
    LEGEND,
    PRISM_LVL,
    PRISM_P,
    HCORE_LVL,
    HCORE_P,
    FLAVOR,
    SECTOR_TEXT,
    BARKS,
    RAM_MIN,
    TH_T,
    TH_R,
    TH_BREAK,
    TH_CAP,
    TH_PULL,
    TH_SELF,
    PH_T,
    PH_OFF,
    WL_T,
    WL_HP,
    WL_W,
    WL_H,
    WL_D,
    PS_T,
    PS_DMG,
    MN_N,
    MN_ARM,
    MN_TRIG,
    MN_DMG,
    MN_SPL,
    MN_T,
    MN_MAX,
    MN_VIS,
    EMP_R,
    EMP_CD,
    EMP_OFF,
    RM_T,
    RM_X,
    RM_TURN,
    RM_DMG,
    RM_KNOCK,
    RC_T,
    RC_HP,
    SC_T,
    SC_R,
    SC_X,
    VT_R,
    VT_DMG,
    ACT_T,
    RAM_K,
    massOf,
    genArena,
    arenaHulk,
    ARENA_HULK,
    HACK_R,
    HACK_FAIL,
    rot4,
    hackSpec,
    hackGen,
    hackEval,
    hackNodeOf,
    genHulks,
    voxSolid,
    packVox,
    AST_C,
    vkey,
    hitsWorldPt,
    HAUL_K,
    ENGINES,
    TRAIL_RECIPES,
    TRAILS,
    STARTERS,
    ROLE,
    skillAct,
    pspd,
    srange,
    CK_T,
    AMB_T,
    AMB_X,
    TUR_T,
    TUR_HP,
    TUR_R,
    TUR_HR,
    TUR_HEAL,
    TUR_SIZE,
    SG_T,
    SG_SPD,
    SG_TURN,
    SG_DMG,
    SG_PROJ,
    SG_HEAT,
    SALV,
    SALV_XP,
    RAW,
    VALUE,
    NAMES2,
    REFINE,
    CRAFT,
    FIT_SLOTS,
    VAULT_KEYS,
    MATERIAL_ORIGIN,
    BIO_SEEDS,
    marketCategory,
    marketTax,
    BAITS,
    BAIT_CAP,
    baitedRig,
    baitedCatch,
    FINISHES,
    PAINT_CASES,
    PAINT_TIERS,
    rollPaint,
    fitBonus,
    carryValue,
    SECTORS,
    GRAVITY,
    VOXEL_DENSITY,
    voxelMaterial,
    gravityMass,
    gravityEdit,
    gravitySphere,
    gravityAt,
    gravityKick,
    gravityDebris,
    packVox,
    gateTo,
    sectorSpot,
    GATE_R,
    RACES,
    RACE_MEDALS,
    medalOf,
    raceGates,
    WRECK_R,
    AST_V,
    ORES,
    ORE_XP,
    ORE_LVL,
    MINE_RANGE,
    MINE_T,
    DOCK_R,
    HUB_R,
    SKILL_MAX,
    CARGO,
    XP_AT,
    levelOf,
    cargoCap,
    genField,
    astRadius,
    rayVoxel,
    SKILLS,
    SHIPSKILL,
    FLARE_T,
    REPAIR,
    REPAIR_T,
    BW_RES,
    BW_SH,
    BW_R,
    LOCK_T,
    HOME_DELAY,
    skillKey,
    skillReset,
    useSkill,
    skillTick,
    skillState,
    setSkillState,
    lockRange,
    lockStep,
    homeStep,
    THR_MIN,
    gunCool,
    gunFire,
    cmdAim,
    shotRand,
    STEP,
    clamp,
    lerp,
    DT,
    DTNAME,
    HULLS,
    WEAPONS,
    SHIELDS,
    PAINTS,
    TIERS,
    tier,
    NAMES,
    DEFLO,
    GUNS,
    GUNS2,
    VOX,
    RING,
    ARENA,
    RESPAWN,
    LOADOUT_TIME,
    COUNTDOWN,
    MODES,
    BEACONS,
    BEACON_R,
    PRICES,
    UPGRADES,
    UP_MAX,
    upCost,
    reward,
    cleanLo,
    cleanUp,
    ownedLo,
    wepOf,
    bestShield,
    stats,
    packet,
    absorb,
    through,
    dps,
    wrange,
    BEAM_SPD,
    beamWorld,
    beamShips,
    beamSphere,
    beamWall,
    skillOf,
    expected,
    rng,
    genRocks,
    fwdOf,
    newShip,
    setLoadout,
    spawnAt,
    fly,
    leadPt,
    segDist,
    torusD,
    hitsWorld,
    collide,
    chooseTgt,
    botThink,
  };
});

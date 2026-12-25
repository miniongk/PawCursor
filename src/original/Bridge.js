(() => {
  if (!window.CatController || !window.CatRig || !window.CatClips) return false;
  const image = document.createElement("canvas");
  const ctx = image.getContext("2d", { willReadFrequently: true });
  const names = ["black", "orange", "snow", "calico", "silver", "mackerel"];
  const palette = [
    ["#fffdf8", "#716f78", "#55a5a1", null],
    ["#fff1d8", "#844b32", "#e6ba50", null],
    ["#b8c1cc", "#384354", "#a7ce6b", "#424855"],
    ["#b48659", "#55301f", "#c2da73", "#4d3027"],
  ];
  palette.forEach(([fur, rim, eye, stripe], index) => {
    CatRig.COATS[names[index + 2]] = {
      ...CatRig.COATS.orange,
      fur,
      rim,
      eye,
      stripe: null,
      lid: "#342e33",
      pupil: "#241f28",
      mouth: "#aa445a",
    };
  });
  // Project the rig's ellipsoids into a small depth buffer before applying pigment.
  // The part nearest to the camera owns each sample. Depth also determines the
  // material coordinates, so the opposite side of a head cannot show through.
  const layer = document.createElement("canvas");
  const surface = layer.getContext("2d");
  let depth, owner, rgba, colors, gap;
  function prepare(width, height) {
    if (layer.width === width && layer.height === height && rgba) return;
    layer.width = width;
    layer.height = height;
    depth = new Float32Array(width * height);
    gap = new Float32Array(width * height);
    owner = new Uint8Array(width * height);
    rgba = surface.createImageData(width, height);
    colors = new Uint32Array(rgba.data.buffer);
  }
  function raster(s, scale, width, height, ox, oy) {
    gap.fill(4);
    depth.fill(-Infinity);
    owner.fill(255);
    colors.fill(0);
    for (let i = 0; i < s.count; i++) {
      const cx = (s.x[i] - ox) * scale - 0.5,
        cy = (s.y[i] - oy) * scale - 0.5;
      const radius = Math.sqrt(s.radius2[i]) * scale + 4 * scale;
      const y0 = Math.max(0, Math.ceil(cy - radius)),
        y1 = Math.min(height - 1, Math.floor(cy + radius));
      const x0 = Math.max(0, Math.ceil(cx - radius)),
        x1 = Math.min(width - 1, Math.floor(cx + radius));
      const xx = s.xx[i] / (scale * scale),
        xy = (2 * s.xy[i]) / (scale * scale),
        yy = s.yy[i] / (scale * scale);
      const zx = s.zx[i] / scale,
        zy = s.zy[i] / scale,
        zz = s.zz[i],
        base = s.d[i];
      for (let y = y0; y <= y1; y++) {
        const dy = y - cy,
          c = 1 - yy * dy * dy,
          b = xy * dy,
          z = base + zy * dy;
        let index = y * width + x0;
        for (let x = x0; x <= x1; x++, index++) {
          const dx = x - cx,
            q = c - dx * (dx * xx + b);
          if (q > 0) {
            const front = z + zx * dx + Math.sqrt(zz * q);
            if (gap[index] !== 0 || front > depth[index]) {
              gap[index] = 0;
              depth[index] = front;
              owner[index] = i;
            }
          } else if (gap[index] > 0) {
            // The outline joins adjacent ellipsoids, most noticeably at ear tips.
            // Only fill unowned gaps. Never overwrite a real surface sample.
            const r = Math.sqrt(1 - q),
              distance = ((r - 1) * Math.sqrt(dx * dx + dy * dy)) / (r * scale);
            if (distance < gap[index]) {
              gap[index] = distance || 1e-6;
              depth[index] = base + (zy * dy + zx * dx) / r;
              owner[index] = i;
            }
          }
        }
      }
    }
  }
  const ink = (rgb) => (0xff000000 | ((rgb & 255) << 16) | (rgb & 0xff00) | (rgb >>> 16)) >>> 0;
  const charcoal = ink(0x292530),
    amber = ink(0xeb8935),
    grey = ink(0x868a94);
  function forehead(x, y, z) {
    // Heart on the forward crown. Its two lobes and point curve with the skull.
    if (z <= 0 || y <= 0) return 0;
    const u = Math.abs(x) / 9.5;
    if (u >= 1) return 0;
    const v = 0.75 * z - 0.661 * y;
    const top = -1.8 - 5.9 * Math.sqrt(4 * u * (1 - u));
    const bottom = 9.2 - 11 * u * Math.sqrt(u);
    return v >= top && v <= bottom ? grey : 0;
  }
  function face(key, x, y, z, band, cream) {
    if (key === "snow") return forehead(x, y, z);
    if (key === "calico") {
      const offset = 3 * Math.sin(0.14 * z) + 0.12 * y;
      if (x < offset - 2 && y > 4.1 + 0.011 * z * z - 0.27 * Math.abs(x)) return charcoal;
      if (x > offset + 1 && y > 5 + 0.008 * z * z - 0.35 * x) return amber;
      return 0;
    }
    if (z < 7) return 0;
    const a = Math.abs(x);
    if (y < -3 && (x * x) / 113 + ((y + 9) * (y + 9)) / 26 < 1) return cream;
    if (y > 6 && (a < 0.17 * (y - 5) || Math.abs(a - 4.6 - 0.2 * y) < 0.17 * (y - 7))) return band;
    if (a > 16 && a < 25 && Math.abs(Math.abs(y + 0.18 * (a - 16) + 3) - 2.5) < 1.3) return band;
    return 0;
  }
  CatRig.ANIMALS.cat.paint = (g, bones, pose, h) => {
    const key = CatRig.coat;
    if (key === "black" || key === "orange") return;
    const s = h.surfaces,
      scale = Math.max(2, Math.min(3, Math.ceil(g.getTransform().a)));
    const width = 144 * scale,
      height = 184 * scale;
    const ox = -72,
      oy = -142;
    prepare(width, height);
    raster(s, scale, width, height, ox, oy);
    const head = bones.head,
      axes = bones.headAxes;
    const hx = h.cross(axes.y, axes.z),
      hy = h.cross(axes.z, axes.x),
      hz = h.cross(axes.x, axes.y);
    const inv = 1 / h.dot(hx, axes.x);
    const base = bones.pelvis,
      spine = h.sub(bones.chest, base);
    const len = Math.max(1, h.len(spine)),
      along = h.nrm(spine),
      up = h.back(bones);
    const lateral = h.nrm(h.cross(up, along)),
      back = h.cross(along, lateral);
    const silver = key === "silver",
      calico = key === "calico";
    const band = ink(silver ? 0x47505d : 0x503129),
      cream = ink(silver ? 0xebf1ef : 0xf6d6a6);
    const parts = [null, bones.legFL, bones.legFR, bones.legBL, bones.legBR];
    const firstTail = s.part.indexOf(h.TAIL);
    let tailEnd = firstTail;
    while (tailEnd + 1 < s.count && s.part[tailEnd + 1] === h.TAIL) tailEnd++;
    for (let i = 0; i < owner.length; i++) {
      const j = owner[i];
      if (j === 255) continue;
      const id = s.part[j];
      if (key === "snow" && id !== h.SKULL) continue;
      if (id === h.EARL || id === h.EARR) {
        if (calico) colors[i] = id === h.EARL ? amber : charcoal;
        continue;
      }
      if (id === h.TAIL) {
        const f = (j - firstTail) / (tailEnd - firstTail);
        if (calico) colors[i] = f > 0.69 ? charcoal : f > 0.32 ? amber : 0;
        else if (f > 0.89 || (f * 5.5) % 1 < 0.37) colors[i] = band;
        continue;
      }
      const x = ox + ((i % width) + 0.5) / scale,
        v = oy + (Math.floor(i / width) + 0.5) / scale;
      const y = depth[i] * h.SE - v * h.CE,
        z = depth[i] * h.CE + v * h.SE;
      if (id === h.SKULL) {
        const dx = x - head.x,
          dy = y - head.y,
          dz = z - head.z;
        colors[i] = face(
          key,
          (dx * hx.x + dy * hx.y + dz * hx.z) * inv,
          (dx * hy.x + dy * hy.y + dz * hy.z) * inv,
          (dx * hz.x + dy * hz.y + dz * hz.z) * inv,
          band,
          cream,
        );
      } else if (id === h.BODY) {
        const dx = x - base.x,
          dy = y - base.y,
          dz = z - base.z;
        const u = (dx * along.x + dy * along.y + dz * along.z) / len;
        const b = dx * back.x + dy * back.y + dz * back.z;
        const w = dx * lateral.x + dy * lateral.y + dz * lateral.z;
        if (calico) {
          if (u < 0.31 + 0.12 * Math.sin(w * 0.25) && b > -0.33 * w - 3) colors[i] = charcoal;
          else if (u > 0.42 - 0.14 * Math.cos(b * 0.4) && u < 1.24 && b > 0.33 * w - 2.2) colors[i] = amber;
          else if ((u - 0.19) ** 2 * 800 + (b + 6) ** 2 < 32 && w > 0) colors[i] = amber;
        } else if (u < 1.08) {
          const spiral = ((u - 0.03) * len) ** 2 + (b - 1) ** 2;
          const t = u * (silver ? 3 : 4) + 0.09 * Math.sin(b * 0.25);
          if (silver && u < 0.47 && Math.abs(w) > 8 && spiral < 143) {
            if (spiral < 19 || (spiral > 58 && spiral < 126)) colors[i] = band;
          } else if (b > -5 && Math.abs(t - Math.round(t)) < 0.038 + 0.16 * Math.min(1, (b + 5) / 16))
            colors[i] = band;
        }
      } else if (parts[id] && calico) {
        const leg = parts[id];
        const dist = Math.hypot(x - leg.hip.x, y - leg.hip.y, z - leg.hip.z);
        if (id === 4 && dist < 12) colors[i] = amber;
        if (id === 3 && dist < 10) colors[i] = charcoal;
        if (id === 2 && dist < 9) colors[i] = amber;
      } else if (parts[id] && !calico) {
        const foot = parts[id].paw;
        const r = (x - foot.x) ** 2 + (y - foot.y) ** 2 + (z - foot.z) ** 2;
        if (r < 105 && id < 3) colors[i] = cream;
        else if ((r > 70 && r < 108) || (r > 167 && r < 220)) colors[i] = band;
      }
    }
    surface.putImageData(rgba, 0, 0);
    g.drawImage(layer, ox, oy, width / scale, height / scale);
  };
  let cat,
    prevX,
    prevY,
    last,
    holding = false,
    hit = 0,
    voice = 0,
    busyBefore = false,
    pending = 0;
  window.paintCat = function (
    px,
    py,
    w,
    h,
    dpi,
    zoom,
    size,
    coat,
    press,
    wheel,
    reset,
    testTime,
    grab,
    busy,
    volume,
    demo,
  ) {
    const stamp = testTime >= 0 ? testTime : performance.now(),
      x = px / dpi,
      y = py / dpi;
    CatRig.coat = names[coat];
    CatClips.animal = CatRig.animal;
    CatRig.COLORS.sticker = coat === 2 ? "#807f8c" : coat === 3 ? "#8b695b" : "#f6f6f3";
    if (!cat || reset) {
      cat = CatController.create({ x, y, scale: zoom, reducedMotion: false });
      prevX = prevY = undefined;
      last = stamp - 16;
      holding = false;
      pending = 0;
      cat.on("hit", (e) => (hit = e.side === "both" ? 3 : e.side === "right" ? 2 : 1));
      cat.on("meow", () => (voice = 1));
    }
    hit = voice = 0;
    cat.setBounds(w / dpi, h / dpi);
    cat.setScale(zoom);
    if (x !== prevX || y !== prevY) {
      cat.pointerMove(x, y, stamp);
      prevX = x;
      prevY = y;
    }
    if (reset || busyBefore !== !!busy) cat.setLoading(!!busy);
    busyBefore = !!busy;
    if (press) cat.press(["", "left", "right", "both"][press], x, y, stamp);
    if (wheel) cat.scroll(0, wheel, stamp);
    if (volume) pending = volume;
    if (pending && cat.state !== "spinFall") {
      cat.meow(pending > 0 ? 1 : 0);
      pending = 0;
    }
    if (grab && !holding) holding = cat.grab({ height: 13, dy: 9 });
    if (!grab && holding) {
      cat.drop();
      holding = false;
    }
    if (demo) cat.trigger(demo);
    const frame = cat.update(Math.min(0.05, Math.max(0.001, (stamp - last) / 1000)), stamp);
    last = stamp;
    if (image.width !== size) image.width = image.height = size;
    const ox = Math.round(frame.x * dpi - size * 0.5),
      oy = Math.round(frame.y * dpi - size * 0.7);
    ctx.resetTransform();
    ctx.clearRect(0, 0, size, size);
    ctx.save();
    ctx.setTransform(dpi, 0, 0, dpi, -ox, -oy);
    CatRig.draw(ctx, frame.pose, {
      x: frame.x,
      y: frame.y,
      scale: frame.scale,
      view: [0, 0, w / dpi, h / dpi],
    });
    ctx.restore();
    const grip = frame.grip;
    return [
      ox,
      oy,
      frame.state,
      hit,
      voice,
      grip ? Math.round(grip.x * dpi - ox) : "",
      grip ? Math.round(grip.y * dpi - oy) : "",
      image.toDataURL().split(",")[1],
    ].join("|");
  };
  return true;
})();

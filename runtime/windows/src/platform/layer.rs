use super::{host, win::*, Point};
use std::cell::Cell;
use std::{
    io,
    mem::size_of,
    ptr,
    rc::Rc,
    time::{Duration, Instant},
};

// Visible windows are ordered by role, even when a lower layer is created
// lazily, reappears or is raised after a desktop switch.
pub(super) struct Stack {
    visible: [Cell<Handle>; 65],
    last: Cell<Instant>,
}
impl Stack {
    pub fn new() -> Rc<Self> {
        Rc::new(Self {
            visible: std::array::from_fn(|_| Cell::new(0)),
            last: Cell::new(Instant::now()),
        })
    }
    fn show(&self, slot: usize, window: Handle) -> io::Result<()> {
        let newly_visible = self.visible[slot].get() == 0;
        let repair = self.last.get().elapsed() >= Duration::from_secs(3);
        if !newly_visible && !repair {
            return Ok(());
        }
        let start = if repair { 0 } else { slot };
        if repair {
            self.last.set(Instant::now());
        }
        for (n, cell) in self.visible.iter().enumerate().skip(start) {
            let h = if n == slot { window } else { cell.get() };
            if h == 0 {
                continue;
            }
            // SWP_NOMOVE | NOSIZE | NOACTIVATE | NOOWNERZORDER
            let flags = if n == slot && newly_visible {
                0x253
            } else {
                0x213
            };
            if unsafe { SetWindowPos(h, -1, 0, 0, 0, 0, flags) } == 0 {
                if n == slot {
                    return Err(io::Error::last_os_error());
                }
            } else {
                cell.set(h);
            }
        }
        Ok(())
    }
}

pub(super) struct Dib {
    pub dc: Handle,
    image: Handle,
    old: Handle,
    bits: *mut u32,
    pub w: u32,
    pub h: u32,
}
impl Dib {
    pub fn new(source: Handle, w: u32, h: u32) -> io::Result<Self> {
        if w == 0
            || h == 0
            || w > 32768
            || h > 32768
            || u64::from(w) * u64::from(h) > 64 * 1024 * 1024
        {
            return Err(io::Error::new(
                io::ErrorKind::InvalidInput,
                "invalid DIB dimensions",
            ));
        }
        let header = BitmapHeader {
            size: size_of::<BitmapHeader>() as u32,
            width: w as i32,
            height: -(h as i32),
            planes: 1,
            depth: 32,
            ..Default::default()
        };
        let mut b = Self {
            dc: unsafe { CreateCompatibleDC(source) },
            image: 0,
            old: 0,
            bits: ptr::null_mut(),
            w,
            h,
        };
        if b.dc == 0 {
            return Err(io::Error::last_os_error());
        }
        unsafe {
            b.image = CreateDIBSection(b.dc, &header, 0, &mut b.bits, 0, 0);
            if b.image == 0 || b.bits.is_null() {
                return Err(io::Error::last_os_error());
            }
            b.old = SelectObject(b.dc, b.image);
            if b.old == 0 || b.old == -1 {
                return Err(io::Error::last_os_error());
            }
            // Expose a fully initialized slice even on the first use.
            ptr::write_bytes(b.bits, 0, (w * h) as usize);
        }
        Ok(b)
    }
    pub fn pixels(&mut self) -> &mut [u32] {
        unsafe { std::slice::from_raw_parts_mut(self.bits, (self.w * self.h) as usize) }
    }
}
impl Drop for Dib {
    fn drop(&mut self) {
        unsafe {
            if self.old != 0 && self.old != -1 {
                SelectObject(self.dc, self.old);
            }
            if self.image != 0 {
                DeleteObject(self.image);
            }
            if self.dc != 0 {
                DeleteDC(self.dc);
            }
        }
    }
}

/// A top-down BGRA backing store and one non-activating, click-through window.
/// The creating UI thread owns both. No painting occurs inside WndProc.
pub struct Layer {
    window: Handle,
    buffer: Option<Dib>,
    stack: Rc<Stack>,
    slot: usize,
    excluded: bool,
}
impl Layer {
    pub(super) fn new(exclude: bool, slot: usize, stack: Rc<Stack>) -> io::Result<Self> {
        let class = wide("PawCursor.Native.Layer.3");
        let title = wide("PawCursor");
        unsafe {
            let module = GetModuleHandleW(ptr::null());
            let descriptor = WindowClass {
                style: 0,
                procedure: host::window_proc,
                cls_extra: 0,
                wnd_extra: 0,
                instance: module,
                icon: 0,
                cursor: 0,
                brush: 0,
                menu: ptr::null(),
                name: class.as_ptr(),
            };
            if RegisterClassW(&descriptor) == 0 {
                let e = io::Error::last_os_error();
                if e.raw_os_error() != Some(1410) {
                    return Err(e);
                } // class already registered
            }
            // WS_EX_NOACTIVATE | WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_TOPMOST
            let window = CreateWindowExW(
                0x0808_00a8,
                class.as_ptr(),
                title.as_ptr(),
                0x8000_0000,
                -20000,
                -20000,
                1,
                1,
                0,
                0,
                module,
                ptr::null_mut(),
            );
            if window == 0 {
                return Err(io::Error::last_os_error());
            }
            let mut layer = Self {
                window,
                buffer: None,
                stack,
                slot,
                excluded: false,
            };
            layer.capture(exclude);
            Ok(layer)
        }
    }
    pub fn hwnd(&self) -> isize {
        self.window
    }
    pub fn privacy_ready(&self) -> bool {
        self.excluded
    }
    pub(super) fn capture(&mut self, exclude: bool) {
        let mut flags = 0;
        self.excluded = !exclude;
        unsafe {
            if !exclude {
                SetWindowDisplayAffinity(self.window, 0);
                return;
            }
            if SetWindowDisplayAffinity(self.window, 0x11) != 0 {
                self.excluded =
                    GetWindowDisplayAffinity(self.window, &mut flags) != 0 && flags == 0x11;
                if !self.excluded {
                    SetWindowDisplayAffinity(self.window, 0);
                }
            }
        }
    }
    /// Unchanged dimensions reuse the same DIB. Write premultiplied 0xAARRGGBB pixels.
    pub fn pixels(&mut self, w: u32, h: u32) -> io::Result<&mut [u32]> {
        if self.buffer.as_ref().map(|b| (b.w, b.h)) != Some((w, h)) {
            self.buffer = Some(Dib::new(0, w, h)?);
        }
        Ok(self.buffer.as_mut().unwrap().pixels())
    }
    pub fn present(&mut self, x: i32, y: i32, alpha: u8) -> io::Result<()> {
        if alpha == 0 {
            self.hide();
            return Ok(());
        }
        let b = self.buffer.as_ref().ok_or_else(|| {
            io::Error::new(io::ErrorKind::InvalidInput, "call pixels before present")
        })?;
        self.submit(b.dc, x, y, b.w as i32, b.h as i32, alpha)
    }
    /// Borrow a synchronous memory DC only for this call. The producer
    /// owns the selected DIB, including any padding beyond the visible box.
    pub fn present_dc(
        &mut self,
        dc: isize,
        x: i32,
        y: i32,
        w: i32,
        h: i32,
        alpha: u8,
    ) -> io::Result<()> {
        if alpha == 0 {
            self.hide();
            return Ok(());
        }
        if dc == 0
            || w < 1
            || h < 1
            || w > 32768
            || h > 32768
            || i64::from(w) * i64::from(h) > 16_777_216
            || !super::lease::fits(dc, w, h).unwrap_or_else(|| {
                let mut surface = Bitmap::default();
                let bytes = size_of::<Bitmap>() as i32;
                unsafe {
                    GetObjectType(dc) == 10
                        && GetObjectW(GetCurrentObject(dc, 7), bytes, &mut surface) == bytes
                        && surface.planes == 1
                        && surface.depth == 32
                        && !surface.pixels.is_null()
                        && w <= surface.width
                        && h <= surface.height
                }
            })
        {
            return Err(io::Error::new(
                io::ErrorKind::InvalidInput,
                "invalid borrowed DIB or crop",
            ));
        }
        self.buffer = None;
        self.submit(dc, x, y, w, h, alpha)
    }
    fn submit(&self, dc: Handle, x: i32, y: i32, w: i32, h: i32, alpha: u8) -> io::Result<()> {
        let size = Point { x: w, y: h };
        let blend = Blend {
            op: 0,
            flags: 0,
            opacity: alpha,
            alpha: 1,
        };
        unsafe {
            if UpdateLayeredWindow(
                self.window,
                0,
                &Point { x, y },
                &size,
                dc,
                &Point::default(),
                0,
                &blend,
                2,
            ) == 0
            {
                return Err(io::Error::last_os_error());
            }
        }
        self.stack.show(self.slot, self.window)
    }
    pub fn hide(&mut self) {
        if self.stack.visible[self.slot].replace(0) != 0 {
            unsafe {
                ShowWindow(self.window, 0);
            }
        }
    }
    pub fn release_pixels(&mut self) {
        self.hide();
        self.buffer = None;
    }
}
impl Drop for Layer {
    fn drop(&mut self) {
        unsafe {
            self.stack.visible[self.slot].set(0);
            SetWindowLongPtrW(self.window, -21, 0);
            DestroyWindow(self.window);
        }
    }
}

//! Rust owns the lifetime of the desktop, not the lifetime of a dialog.
//! Every window, native frame lease and model call is confined to this thread.
use crate::{
    bridge::{Action, Bridge},
    clock::{self, Clock},
    pacing::{Cadence, Wait},
    platform::{self, Command, Desktop, Input, Monitor, Rect},
    rewards::Rewards,
    scene::{Scene, Tick},
    services::Services,
    session::{self, Instance, Launch, Watch},
    settings::{Fade, Settings},
    storage::{look_stamp, Result},
};
use std::{
    path::{Path, PathBuf},
    time::Instant,
};

pub struct Host {
    pub desktop: Desktop,
    pub bridge: Bridge,
    pub scene: Scene,
    pub settings: Settings,
    pub paused: bool,
    pub drawn: u64,
    pub ticks: u64,
    pub last_child: Option<(Action, i32)>,
    dir: PathBuf,
    isolated: bool,
    suspended: bool,
    legacy: bool,
    quit: bool,
    panel: bool,
    menu: bool,
    hidden: bool,
    reset: bool,
    cursor: bool,
    previous_buttons: i32,
    alpha: u8,
    footprint: Option<Rect>,
    stamp: Option<[u8; 32]>,
    watch: Watch,
    legacy_poll: u64,
    ignore_until: u64,
    probe_at: u64,
    retry_at: u64,
    attempts: u8,
    park_at: u64,
    fade: Fade,
    cadence: Cadence,
    services: Services,
    service_tick: u64,
    clock: Clock,
    clock_tick: u64,
    rewards: Rewards,
    reward_tick: u64,
    greet_until: u64,
    offer_after: u64,
    rotate_after: u64,
}
impl Host {
    pub fn new(
        root: &Path,
        dir: &Path,
        instance: Option<&Instance>,
        launch: Launch,
    ) -> Result<Self> {
        let isolated = instance.is_none();
        std::fs::create_dir_all(dir)?;
        let now = clock::tick();
        let loaded = Settings::read(dir, isolated);
        let failed = loaded.is_err();
        let settings = loaded.unwrap_or_else(|_| Settings {
            muted: true,
            ..Default::default()
        });
        let legacy = !isolated && session::legacy();
        let mut opts = settings.options(false, isolated);
        opts.input &= !legacy;
        let mut desktop = Desktop::new(opts)?;
        if let Some(instance) = instance {
            instance.attach(&mut desktop)?;
        }
        let mut bridge = Bridge::new(root, dir, isolated)?;
        let scene = Scene::new(root, dir, isolated)?;
        if launch.studio || legacy && !launch.login {
            bridge.request(Action::Studio);
        } else if !isolated
            && !legacy
            && !dir
                .join(r"Companions\.verified\grove-v1.installed")
                .is_file()
        {
            bridge.request(Action::Sync);
        }
        let services = Services::new(dir, isolated, now, bridge.helper.ai_off());
        let mut host = Self {
            desktop,
            bridge,
            scene,
            settings,
            paused: false,
            drawn: 0,
            ticks: 0,
            last_child: None,
            dir: dir.into(),
            isolated,
            suspended: false,
            legacy,
            quit: false,
            panel: false,
            menu: false,
            hidden: true,
            reset: true,
            cursor: false,
            previous_buttons: 0,
            alpha: 0,
            footprint: None,
            stamp: look_stamp(dir).ok(),
            watch: Watch::new(),
            legacy_poll: now + 2000,
            ignore_until: 0,
            probe_at: now + 1000,
            retry_at: if failed { now + 1000 } else { 0 },
            attempts: 0,
            park_at: 0,
            fade: Fade::default(),
            cadence: Cadence::new(Instant::now()),
            services,
            service_tick: now,
            clock: Clock::default(),
            clock_tick: 0,
            rewards: Rewards::load(dir),
            reward_tick: 0,
            greet_until: if launch.login { 0 } else { now + 15_000 },
            offer_after: 0,
            rotate_after: 0,
        };
        host.configure();
        Ok(host)
    }
    fn configure(&mut self) {
        let mut opts = self
            .settings
            .options(self.scene.role().classic(), self.isolated);
        opts.paused = self.paused || self.legacy;
        opts.input &= !self.legacy;
        opts.panel_open = self.panel;
        opts.menu_open = self.menu;
        self.desktop.configure(opts);
        if !self.isolated {
            let hint = self
                .scene
                .hint(&self.settings, opts.paused, self.desktop.hotkeys());
            self.desktop.tray_hint(&hint);
        }
    }
    fn hide(&mut self) {
        if self.hidden {
            return;
        }
        self.hidden = true;
        self.park_at = clock::tick() + 2500;
        self.scene.stop();
        self.cursor = false;
        let _ = self.scene.laser(&mut self.desktop, None);
        self.desktop.hide();
        self.desktop.hide_layers();
        self.desktop.release_pixels();
        self.services.cancel();
        self.cadence.reset();
        self.reset = true;
        self.footprint = None;
        self.previous_buttons = 0;
        self.alpha = 0;
    }
    fn reset_motion(&mut self) {
        self.reset = true;
        self.footprint = None;
        self.alpha = 0;
        self.cadence.reset();
        self.fade = Fade::default();
        self.desktop.flush_input();
        self.ignore_until = clock::tick() + 150;
    }
    fn ui_state(&mut self) {
        if self.bridge.active() {
            // A cross-midnight clock retry in Studio must use its live pause
            // state. The child's exit status remains the final authority.
            let paused = self.bridge.paused();
            if self.paused != paused {
                self.paused = paused;
                self.clock_tick = 0;
                if paused {
                    self.hide();
                }
                self.reset_motion();
                self.configure();
            }
        }
        let panel = self.bridge.visible();
        let menu = matches!(self.bridge.action(), Some(Action::Menu(_))) && !panel;
        if self.panel != panel || self.menu != menu {
            self.panel = panel;
            self.menu = menu;
            if panel {
                self.hide();
            }
            if menu {
                self.services.cancel();
            }
            self.configure();
        }
    }
    fn reopen(&mut self) {
        if self.panel {
            if let Some(pid) = self.bridge.pid() {
                session::focus(pid);
            }
        } else {
            self.bridge.request(Action::Studio);
        }
    }
    pub fn command(&mut self, command: Command) {
        match command {
            Command::Quit | Command::Wake(0) => self.quit = true,
            Command::Wake(1) => self.reopen(),
            Command::Wake(2) => {
                if self.panel && !self.legacy {
                    self.bridge.request(Action::Studio)
                }
            }
            Command::Studio => self.bridge.request(Action::Studio),
            Command::Menu(point) => self.bridge.request(Action::Menu(point)),
            Command::Update => self.bridge.request(self.services.take_update()),
            Command::Pause => {
                if self.bridge.active() {
                    self.bridge.pause();
                } else if !self.legacy {
                    self.paused = !self.paused;
                    if self.paused {
                        self.rewards.stop();
                        self.hide();
                    }
                    self.reward_tick = 0;
                    self.reset_motion();
                    self.configure();
                }
            }
            Command::Suspend => {
                self.suspended = true;
                self.hide();
                if !self.bridge.active() {
                    self.rewards.stop();
                }
                self.greet_until = 0;
            }
            Command::Resume => {
                self.suspended = false;
                self.reward_tick = 0;
                self.clock_tick = 0;
                self.reset_motion();
            }
            Command::Display => {
                // Display notifications also belong to a moving layered
                // window. Do not cancel a drag or drop a queued click.
                self.cadence.reset();
                self.footprint = None;
            }
            // Never interpret pointers or launch paths from external messages.
            Command::App(..) | Command::Wake(_) => {}
        }
    }
    fn failure(&mut self) {
        if !self.isolated {
            let warning = match self.settings.lang {
                0 => "未能完成操作。请检查文件夹是否完整，或退出后重新解压。",
                1 => "未能完成操作。請檢查資料夾是否完整，或退出後重新解壓縮。",
                3 => "操作を完了できませんでした。ファイル一式をご確認ください。",
                4 => "작업을 완료할 수 없습니다. 프로그램 파일을 확인하세요.",
                _ => "Could not finish the action. Please check the extracted application files.",
            };
            self.desktop.balloon("PawCursor", warning, true);
        }
    }
    fn retry(&mut self, t: u64) {
        self.retry_at = t + (1000u64 << self.attempts.min(5)).min(30000);
        self.attempts = self.attempts.saturating_add(1);
    }
    fn read_back(&mut self, t: u64, catalog: bool) {
        let before = self.scene.role();
        let Ok(next) = Settings::read(&self.dir, self.isolated) else {
            self.retry(t);
            self.configure();
            return;
        };
        let Ok(stamp) = look_stamp(&self.dir) else {
            self.retry(t);
            self.configure();
            return;
        };
        let changed = Some(stamp) != self.stamp;
        let applied = if catalog {
            self.scene.reload_packs()
        } else if changed {
            self.scene.reload()
        } else {
            Ok(())
        };
        if applied.is_err() || self.scene.needs_retry() {
            self.retry(t);
        } else {
            self.attempts = 0;
            self.retry_at = 0;
            self.stamp = Some(stamp);
        }
        if self.scene.role() != before || self.settings != next || changed {
            self.scene.stop();
            self.cursor = false;
            self.reset_motion();
        }
        self.settings = next;
        self.services
            .configure(&self.dir, t, self.bridge.helper.ai_off());
        self.configure();
    }
    fn finish_ui(&mut self, action: Action, code: i32, t: u64) -> Result<()> {
        self.last_child = Some((action, code));
        match code {
            0 => self.paused = false,
            10 => self.paused = true,
            20 => {
                self.quit = true;
                return Ok(());
            }
            _ => self.failure(),
        }
        self.panel = false;
        self.menu = false;
        self.rewards
            .after_ui(action == Action::Drop && self.bridge.delivered());
        self.reward_tick = 0;
        self.offer_after = t + if action == Action::Drop { 3500 } else { 450 };
        if action == Action::Rotate {
            self.rotate_after = t + 60_000;
        }
        self.legacy_poll = 0;
        self.read_back(t, false);
        self.desktop.flush_input();
        self.ignore_until = t + 150;
        Ok(())
    }
    fn share(&mut self, t: u64) {
        let footprint = if !self.hidden && self.alpha > 0 {
            self.footprint
        } else {
            None
        };
        self.bridge
            .write_state(&self.desktop, &self.clock, t, self.isolated, footprint);
    }
    fn start_ui(&mut self, t: u64) {
        // Do not let the Rust ledger write even a checkpoint while a Studio
        // instance owns this profile, including the menu and gift animation.
        self.rewards.stop();
        self.services.cancel();
        self.share(t);
        self.last_child = None;
        if self.bridge.start(self.paused).is_err() {
            self.failure();
            self.reward_tick = 0;
            self.offer_after = t + 15_000;
            self.rotate_after = t + 60_000;
        }
        self.ui_state();
    }
    fn manage(&mut self, t: u64) -> Result<()> {
        while let Some(command) = self.desktop.command() {
            self.command(command);
        }
        if self.quit {
            return Ok(());
        }
        if let Some((action, code)) = self.bridge.finished() {
            self.finish_ui(action, code, t)?;
        }
        if self.quit {
            return Ok(());
        }
        if !self.isolated && t >= self.legacy_poll {
            let legacy = session::legacy();
            self.legacy_poll = t + if legacy { 360 } else { 2500 };
            if self.legacy != legacy {
                self.legacy = legacy;
                if legacy {
                    self.hide();
                }
                self.reset_motion();
                self.configure();
            } else if !legacy && self.desktop.retry_hotkeys() {
                self.configure();
            }
        }
        if self.bridge.active() {
            self.ui_state();
            if self.bridge.changed() {
                if let Ok(next) = Settings::read(&self.dir, self.isolated) {
                    self.settings = next;
                    self.configure();
                }
            }
            if self.bridge.retry_clock() {
                self.clock.retry_now();
                self.clock_tick = 0;
            }
        }
        let active = !self.paused && !self.suspended && !self.legacy;
        if !active {
            self.greet_until = 0;
        }
        if t >= self.clock_tick {
            self.clock.poll(t, active && !self.isolated);
            self.clock_tick = t + if self.clock.pending() { 200 } else { 1000 };
        }
        if !self.bridge.active() && self.bridge.requested() && !self.suspended {
            self.start_ui(t);
        }
        if self.bridge.active() {
            self.share(t);
        } else if t >= self.reward_tick {
            let day = self.clock.at(t);
            self.rewards.pulse(
                day,
                t,
                if self.isolated {
                    Some(0)
                } else {
                    session::idle_ms()
                },
                active,
                t < self.greet_until,
            );
            if day.is_some() {
                self.greet_until = 0;
            }
            self.reward_tick = t + if self.clock.pending() {
                250
            } else {
                self.rewards.next_ms()
            };
        }
        let ready = !self.bridge.active() && !self.suspended;
        if self.watch.poll(&self.dir, t, ready) || ready && self.retry_at != 0 && t >= self.retry_at
        {
            self.read_back(t, true);
        }
        if ready && t >= self.probe_at {
            self.probe_at = t + 1000;
            let before = self.scene.role();
            if self.scene.needs_retry() && self.retry_at == 0 {
                self.retry(t);
            }
            if self.scene.role() != before {
                self.scene.stop();
                self.cursor = false;
                self.reset_motion();
                self.configure();
            }
        }
        if t >= self.service_tick {
            self.service_tick = t + 250;
            self.services.poll(
                &self.bridge.helper,
                &mut self.desktop,
                t,
                self.settings.lang,
                active && !self.bridge.active() && !self.hidden,
            );
        }
        Ok(())
    }
    fn background_ui(&mut self, t: u64, i: &Input) {
        if self.isolated
            || self.bridge.active()
            || self.bridge.requested()
            || t < self.ignore_until
            || i.dragging
            || i.menu
            || i.no_pointer
            || i.busy
            || i.buttons != 0
            || self.previous_buttons != 0
            || i.raw != 0
        {
            return;
        }
        if t >= self.offer_after && self.rewards.offer() {
            self.offer_after = t + 180;
            if self.alpha == 0
                || i.obscured
                || i.precision
                || i.text_pointer
                || platform::interrupts_fullscreen(i.pointer)
            {
                return;
            }
            let Some(idle) = session::idle_ms() else {
                return;
            };
            if idle >= if i.caret.is_some() { 1250 } else { 480 } && idle < 30_000 {
                self.bridge.request(Action::Drop);
            }
        } else if t >= self.rotate_after
            && !self.scene.role().duo()
            && self.rewards.rotation_due()
            && !self.rewards.offer()
            && !platform::interrupts_fullscreen(i.pointer)
        {
            self.bridge.request(Action::Rotate);
        }
    }
    pub fn frame(&mut self, synthetic: Option<Input>) -> Result<Option<Wait>> {
        let t = clock::tick();
        self.manage(t)?;
        if self.quit {
            return Ok(None);
        }
        if self.hidden && self.park_at != 0 && t >= self.park_at {
            self.park_at = 0;
            self.scene.park()?;
        }
        if self.suspended || self.paused || self.legacy || self.panel {
            self.hide();
            return Ok(Some(Wait::idle(if self.bridge.active() {
                60
            } else if self.suspended {
                1000
            } else if self.legacy {
                180
            } else {
                500
            })));
        }
        if self.menu {
            return Ok(Some(Wait::idle(48)));
        }
        let role = self.scene.role();
        let input = match synthetic {
            Some(i) => i,
            None => self.desktop.sample(role.pin()),
        };
        if input.suspended
            || input.game_hidden
            || input.fullscreen
            || input.work.width() == 0
            || input.work.height() == 0
        {
            self.hide();
            return Ok(Some(Wait::idle(if input.game_hidden {
                48
            } else if input.fullscreen {
                platform::FULLSCREEN_POLL_MS
            } else {
                200
            })));
        }
        self.background_ui(t, &input);
        self.previous_buttons = input.buttons;
        self.hidden = false;
        self.park_at = 0;
        if !self.isolated && !self.cursor {
            if !self.scene.set_cursor(&self.settings, true) {
                self.settings.toy = 0;
            }
            self.cursor = true;
        }
        let s = &self.settings;
        let sample = self
            .cadence
            .sample(Instant::now(), &input, s.rate, s.reduced, self.reset);
        let scan = !self.isolated
            && role.smart()
            && s.find_space
            && !s.reduced
            && !self.bridge.active()
            && input.work.contains(input.pointer);
        let nearby = self.desktop.space_map(
            &input,
            scan,
            role.group(),
            role.duo(),
            role.size == 2,
            self.footprint,
        );
        let simulated = [Monitor {
            work: input.work,
            dpi: input.dpi,
        }];
        let monitors = if synthetic.is_some() {
            &simulated[..]
        } else {
            self.desktop.monitors()
        };
        let paint = sample.paint;
        let step = Tick {
            time: sample.time,
            dt: sample.dt,
            paint,
            reset: self.reset,
            input: &input,
            settings: s,
            nearby: nearby.as_ref(),
            monitors,
            demo: None,
        };
        let frame = self.scene.step(&step)?;
        self.ticks += 1;
        self.reset = false;
        self.fade.step(s, &input, sample.time, sample.dt);
        self.footprint = frame.footprint();
        self.alpha = frame.alpha();
        let alpha = self.fade.apply(s, self.alpha);
        let laser = role.kind == 0
            && s.toy == 1
            && s.laser
            && !s.reduced
            && !input.no_pointer
            && self.alpha == 255;
        let interval = if laser && !role.classic() {
            10
        } else {
            frame.interval_ms()
        };
        frame.present(&mut self.desktop, s, &self.fade, paint)?;
        if paint && frame.drawn() {
            self.drawn += 1;
        }
        if paint || !laser {
            self.scene.laser(
                &mut self.desktop,
                laser.then_some((input.pointer, sample.time, input.dpi)),
            )?;
        }
        if !self.isolated {
            self.services.follow(
                &self.bridge.helper,
                t,
                &self.scene,
                &input,
                alpha,
                self.alpha,
                !self.bridge.active(),
            );
        }
        let mut wait = self.cadence.plan(
            interval,
            self.alpha != 0,
            self.desktop.raw_available(),
            input.hz,
            s.rate,
            s.reduced,
        );
        if self.bridge.active() {
            wait.limit(60);
        }
        if !self.bridge.active() && self.bridge.requested() {
            wait.limit(1);
        }
        Ok(Some(wait))
    }
    pub fn run(&mut self) -> Result<()> {
        while let Some(wait) = self.frame(None)? {
            if !wait.pump(&mut self.desktop) {
                break;
            }
        }
        Ok(())
    }
}
impl Drop for Host {
    fn drop(&mut self) {
        self.hide();
        self.services.cancel();
        if self.bridge.active() {
            self.bridge.shutdown();
        } else {
            self.rewards.stop();
        }
    }
}

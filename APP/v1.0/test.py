import sys
import os
import errno
import random
import shutil
from datetime import datetime
from pathlib import Path

from PyQt5.QtWidgets import (QApplication, QLabel, QMainWindow, QSystemTrayIcon,
                             QMenu, QAction, QStyle)
from PyQt5.QtGui import QPixmap, QIcon, QDesktopServices
from PyQt5.QtCore import Qt, QTimer, QUrl


ASSETS = Path(getattr(sys, '_MEIPASS', Path(__file__).resolve().parent.parent)) / 'assets'
STORAGE = Path.home() / '.chomik'


def move_file(source, directory):
    source = Path(source).resolve()
    directory = directory.resolve()
    if not source.is_file():
        raise OSError('Only existing files can be moved')
    if source.parent == directory:
        return
    directory.mkdir(parents=True, exist_ok=True)
    number = 0
    while True:
        name = source.name if number == 0 else f'{source.stem} ({number}){source.suffix}'
        destination = directory / name
        if destination.exists():
            number += 1
            continue
        try:
            # Windows rename refuses to overwrite an existing destination.
            source.rename(destination)
            return
        except FileExistsError:
            number += 1
        except OSError as exc:
            if exc.errno != errno.EXDEV and getattr(exc, 'winerror', None) != 17:
                raise
            # Exclusive creation keeps existing files safe on another disk.
            try:
                output = destination.open('xb')
            except FileExistsError:
                number += 1
                continue
            try:
                with output, source.open('rb') as input_file:
                    shutil.copyfileobj(input_file, output)
                shutil.copystat(source, destination)
                source.unlink()
                return
            except Exception:
                destination.unlink()
                raise


class ChomikEngine:
    def __init__(self, cfg_path):
        self.animations = {}
        lines = [line.strip() for line in cfg_path.read_text(encoding='utf-8').splitlines()
                 if line.strip() and not line.startswith('#')]
        i = 0
        while i < len(lines):
            name, count = lines[i], int(lines[i + 1])
            frames = []
            for line in lines[i + 2:i + 2 + count]:
                filename, delay = line.split()
                path = cfg_path.parent / filename
                if not path.is_file():
                    raise FileNotFoundError(path)
                frames.append((str(path), int(delay)))
            if count:
                self.animations[name] = frames
            i += count + 2
        if not self.animations.get('AnimMainIdle'):
            raise ValueError('AnimMainIdle is missing')
        self.loops_left = 0

    def next_idle(self):
        chance = random.random()
        if chance < 0.05:
            self.loops_left = random.randint(1, 10)
            return 'AnimTypingStart'
        if chance < 0.2:
            self.loops_left = random.randint(1, 10)
            return f'AnimIdleStart{random.randint(1, 3)}'
        if chance < 0.3:
            return 'AnimScreenshotFinish'
        if chance < 0.8:
            idles = [name for name in self.animations if name.startswith('AnimIdle')
                     and name[8:].isdigit()]
            if idles:
                return random.choice(idles)
        return 'AnimMainIdle'

    def next_state(self, state):
        if state.startswith('AnimIdleStart'):
            return f'AnimIdleLoop{state[13:]}'
        if state.startswith('AnimIdleLoop'):
            self.loops_left -= 1
            return state if self.loops_left > 0 else f'AnimIdleFinish{state[12:]}'
        if state == 'AnimTypingStart':
            return 'AnimTyping'
        if state == 'AnimTyping':
            self.loops_left -= 1
            return state if self.loops_left > 0 else 'AnimTypingStop'
        if state == 'AnimMainIdle':
            return self.next_idle()
        return 'AnimMainIdle'


class ChomikWindow(QMainWindow):
    def __init__(self):
        super().__init__()
        self.engine = ChomikEngine(ASSETS / 'anims.cfg')
        self.setWindowFlags(Qt.FramelessWindowHint | Qt.WindowStaysOnTopHint | Qt.Tool)
        self.setAttribute(Qt.WA_TranslucentBackground)
        self.setAcceptDrops(True)
        self.label = QLabel(self)
        self.setCentralWidget(self.label)
        self.current_anim = 'AnimMainIdle'
        self.frame_idx = 0
        self.old_pos = None
        self.file_drag = False
        self.drop_succeeded = False
        self.capturing = False
        self.timer = QTimer(self)
        self.timer.setSingleShot(True)
        self.timer.timeout.connect(self.update_frame)
        self.setup_tray()
        self.update_frame()
        self.show()

    def setup_tray(self):
        self.tray_icon = QSystemTrayIcon(self)
        icon = QIcon(str(ASSETS / 'chomik.png'))
        if icon.isNull():
            icon = self.style().standardIcon(QStyle.SP_ComputerIcon)
        self.tray_icon.setIcon(icon)
        self.tray_menu = QMenu()
        self.tray_menu.addAction('Screenshot', self.take_screenshot)
        self.music_action = QAction('Music animation', self, checkable=True)
        self.music_action.toggled.connect(self.toggle_music)
        self.tray_menu.addAction(self.music_action)
        self.tray_menu.addAction('Open .chomik', self.open_storage)
        self.tray_menu.addAction('Exit', QApplication.quit)
        self.tray_icon.setContextMenu(self.tray_menu)
        self.tray_icon.setToolTip('Chomik')
        self.tray_icon.show()

    def play(self, name):
        self.current_anim = name if name in self.engine.animations else 'AnimMainIdle'
        self.frame_idx = 0

    def next_state(self):
        state = self.current_anim
        if state in ('AnimCharacterMoveStart', 'AnimCharacterMoving'):
            return 'AnimCharacterMoving' if self.old_pos is not None else 'AnimCharacterMoveFinish'
        if state in ('AnimDragFileStart', 'AnimDragFileProcessing'):
            if self.file_drag:
                return 'AnimDragFileProcessing'
            return 'AnimDragFileFinish' if self.drop_succeeded else 'AnimDragFileCancel'
        if state in ('AnimMusicStart', 'AnimMusicLoop'):
            return 'AnimMusicLoop' if self.music_action.isChecked() else 'AnimMusicFinish'
        return self.engine.next_state(state)

    def update_frame(self):
        self.timer.stop()
        frames = self.engine.animations[self.current_anim]
        if self.frame_idx >= len(frames):
            self.play(self.next_state())
            frames = self.engine.animations[self.current_anim]
        path, delay = frames[self.frame_idx]
        pixmap = QPixmap(path)
        if not pixmap.isNull():
            self.label.setPixmap(pixmap)
            self.setFixedSize(pixmap.size())
        self.frame_idx += 1
        self.timer.start(delay)

    def mousePressEvent(self, event):
        if event.button() != Qt.LeftButton or self.file_drag or self.capturing:
            return
        pixmap = self.label.pixmap()
        pos = self.label.mapFrom(self, event.pos())
        if pixmap and (not pixmap.rect().contains(pos) or pixmap.toImage().pixelColor(pos).alpha() < 50):
            event.ignore()
            return
        self.old_pos = event.globalPos()
        self.music_action.setChecked(False)
        self.play('AnimCharacterMoveStart')
        self.update_frame()

    def mouseMoveEvent(self, event):
        if self.old_pos is not None:
            self.move(self.pos() + event.globalPos() - self.old_pos)
            self.old_pos = event.globalPos()

    def mouseReleaseEvent(self, event):
        if event.button() == Qt.LeftButton:
            self.old_pos = None

    def dragEnterEvent(self, event):
        if self.capturing or self.old_pos is not None or not event.mimeData().hasUrls():
            event.ignore()
            return
        if not any(url.isLocalFile() and Path(url.toLocalFile()).is_file()
                   for url in event.mimeData().urls()):
            event.ignore()
            return
        if not event.possibleActions() & Qt.MoveAction:
            event.ignore()
            return
        self.file_drag = True
        self.drop_succeeded = False
        self.music_action.setChecked(False)
        self.play('AnimDragFileStart')
        self.update_frame()
        event.setDropAction(Qt.MoveAction)
        event.accept()

    def dragMoveEvent(self, event):
        if self.file_drag:
            event.setDropAction(Qt.MoveAction)
            event.accept()

    def dragLeaveEvent(self, event):
        self.file_drag = False
        self.drop_succeeded = False
        event.accept()

    def dropEvent(self, event):
        if not self.file_drag:
            event.ignore()
            return
        self.file_drag = False
        failures = []
        for url in event.mimeData().urls():
            try:
                if not url.isLocalFile():
                    raise OSError('Only local files can be moved')
                move_file(url.toLocalFile(), STORAGE)
                self.drop_succeeded = True
            except OSError as exc:
                failures.append(f'{url.fileName()}: {exc}')
        if self.drop_succeeded and not failures:
            event.setDropAction(Qt.MoveAction)
            event.accept()
        else:
            event.ignore()
        if failures:
            self.tray_icon.showMessage('File transfer', '\n'.join(failures))

    def toggle_music(self, enabled):
        if enabled and not (self.file_drag or self.old_pos is not None or self.capturing):
            self.play('AnimMusicStart')
            self.update_frame()
        elif enabled:
            self.music_action.setChecked(False)

    def take_screenshot(self):
        if self.capturing or self.file_drag or self.old_pos is not None:
            return
        self.capturing = True
        self.music_action.setChecked(False)
        self.timer.stop()
        self.hide()
        QTimer.singleShot(250, self.save_screenshot)

    def save_screenshot(self):
        try:
            screenshot = QApplication.primaryScreen().grabWindow(0)
            directory = STORAGE / 'screenshots'
            directory.mkdir(parents=True, exist_ok=True)
            path = directory / f'screenshot_{datetime.now():%Y-%m-%d_%H-%M-%S-%f}.png'
            if not screenshot.save(str(path), 'PNG'):
                raise OSError('Could not save the screenshot')
            self.play('AnimScreenshotFinish')
            self.tray_icon.showMessage('Screenshot', f'Saved to {path}')
        except OSError as exc:
            self.tray_icon.showMessage('Screenshot failed', str(exc))
        finally:
            self.capturing = False
            self.show()
            self.update_frame()

    def open_storage(self):
        try:
            STORAGE.mkdir(parents=True, exist_ok=True)
            QDesktopServices.openUrl(QUrl.fromLocalFile(str(STORAGE)))
        except OSError as exc:
            self.tray_icon.showMessage('Cannot open .chomik', str(exc))


if __name__ == '__main__':
    app = QApplication(sys.argv)
    app.setQuitOnLastWindowClosed(False)
    window = ChomikWindow()
    sys.exit(app.exec_())

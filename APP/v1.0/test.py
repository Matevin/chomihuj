import sys
import os
import random
from PyQt5.QtWidgets import (QApplication, QLabel, QMainWindow, 
                             QSystemTrayIcon, QMenu, QAction, QStyle)
from PyQt5.QtGui import QPixmap, QIcon
from PyQt5.QtCore import Qt, QTimer, QPoint

def resource_path(relative_path):
    """Нужно для корректной работы путей при сборке в .exe"""
    try:
        base_path = sys._MEIPASS
    except Exception:
        base_path = os.path.abspath(".")
    return os.path.join(base_path, relative_path)

class ChomikEngine:
    """Логика парсинга и выбора анимаций"""
    def __init__(self, cfg_path):
        self.animations = {}
        self.load_cfg(resource_path(cfg_path))
        self.loops_left = 0 
        
    def load_cfg(self, path):
        if not os.path.exists(path):
            print(f"Ошибка: {path} не найден")
            return

        with open(path, 'r', encoding='utf-8') as f:
            lines = [l.strip() for l in f.readlines() if l.strip()]

        i = 0
        while i < len(lines):
            line = lines[i]
            if line.startswith("Anim"):
                name = line
                try:
                    count = int(lines[i+1])
                    frames = []
                    for j in range(count):
                        parts = lines[i + 2 + j].split()
                        img_name = parts[0]
                        delay = int(parts[1])
                        # Используем resource_path для каждого кадра
                        full_path = resource_path(img_name)
                        frames.append({'img': full_path, 'delay': delay})
                    self.animations[name] = frames
                    i += 2 + count
                except (ValueError, IndexError):
                    i += 1
            else:
                i += 1

    def get_next_state(self, current_state):
        # --- Логика составных Idle (Start -> Loop x N -> Finish) ---
        if current_state in ["AnimIdleStart1", "AnimIdleStart2", "AnimIdleStart3"]:
            suffix = current_state[-1]
            return f"AnimIdleLoop{suffix}"

        if "AnimIdleLoop" in current_state:
            suffix = current_state[-1]
            self.loops_left -= 1
            if self.loops_left > 0:
                return current_state 
            else:
                return f"AnimIdleFinish{suffix}"

        # --- Логика Typing ---
        if current_state == "AnimTypingStart":
            return "AnimTyping"

        if current_state == "AnimTyping":
            self.loops_left -= 1
            if self.loops_left > 0:
                return "AnimTyping"
            else:
                return "AnimTypingStop"

        # Возврат в покой
        if any(x in current_state for x in ["Finish", "Stop", "AnimIdle1", "AnimIdle2", "AnimIdle3", "AnimIdle4", "AnimIdle5", "AnimIdle6", "AnimIdle8"]):
            return "AnimMainIdle"

        # --- Основной выбор ---
        if current_state == "AnimMainIdle":
            rand = random.random()
            if rand < 0.05:
                self.loops_left = random.randint(1, 10)
                return "AnimTypingStart"
            elif rand < 0.2:
                choice = random.randint(1, 3)
                self.loops_left = random.randint(1, 10) 
                return f"AnimIdleStart{choice}"
            elif rand < 0.3:
                return "AnimScreenshotFinish"
            elif rand < 0.8:
                idles = ["AnimIdle1", "AnimIdle2", "AnimIdle3", "AnimIdle4", "AnimIdle5", "AnimIdle6", "AnimIdle8"]
                return random.choice(idles)

        return "AnimMainIdle"

class ChomikWindow(QMainWindow):
    def __init__(self):
        super().__init__()
        self.engine = ChomikEngine("anims.cfg")
        
        # Настройки окна
        self.setWindowFlags(Qt.FramelessWindowHint | Qt.WindowStaysOnTopHint | Qt.Tool)
        self.setAttribute(Qt.WA_TranslucentBackground)
        
        self.label = QLabel(self)
        self.setCentralWidget(self.label)
        
        # Инициализация трея
        self.setup_tray()
        
        self.current_anim = "AnimMainIdle"
        self.frame_idx = 0
        self.old_pos = None
        
        self.is_dragging = False
        self.pending_drag = False  
        self.drag_started = False  
        self.drag_released = False  
        self.current_frame_delay = 0

        self.timer = QTimer(self)
        self.timer.timeout.connect(self.update_frame)
        
        self.update_frame()
        self.show()

    def setup_tray(self):
        # Привязываем иконку к self, чтобы она не удалялась из памяти
        self.tray_icon = QSystemTrayIcon(self)
        
        icon_path = resource_path("chomik.png")
        self.tray_icon_img = QIcon(icon_path)
        
        if not self.tray_icon_img.isNull():
            self.tray_icon.setIcon(self.tray_icon_img)
        else:
            self.tray_icon.setIcon(self.style().standardIcon(QStyle.SP_ComputerIcon))

        # Создаем меню
        self.tray_menu = QMenu() # Тоже сохраняем в self
        exit_action = QAction("exit", self)
        exit_action.triggered.connect(QApplication.quit)
        self.tray_menu.addAction(exit_action)
        
        self.tray_icon.setContextMenu(self.tray_menu)
        self.tray_icon.setToolTip("chomik")
        
        # Важно: Сначала показываем, потом проверяем видимость
        self.tray_icon.show()
        

    def is_on_long_frame(self):
        return self.current_frame_delay > 1000
    
    def is_looping_idle(self):
        return "AnimIdleLoop" in self.current_anim

    def start_drag_animation(self):
        self.current_anim = "AnimCharacterMoveStart"
        self.frame_idx = 0
        self.pending_drag = False
        self.timer.stop()
        self.update_frame()

    def update_frame(self):
        anim_data = self.engine.animations.get(self.current_anim)
        if not anim_data:
            self.current_anim = "AnimMainIdle"
            anim_data = self.engine.animations.get(self.current_anim)

        if not anim_data: return

        frame = anim_data[self.frame_idx]
        pixmap = QPixmap(frame['img'])
        
        if not pixmap.isNull():
            self.label.setPixmap(pixmap)
            self.resize(pixmap.size())

        self.current_frame_delay = frame['delay']
        self.frame_idx += 1
        
        if self.frame_idx >= len(anim_data):
            self.frame_idx = 0
            if self.current_anim == "AnimCharacterMoveStart":
                self.current_anim = "AnimCharacterMoving"
                self.drag_started = True
                if self.drag_released:
                    self.current_anim = "AnimCharacterMoveFinish"
            elif self.current_anim == "AnimCharacterMoving":
                if self.is_dragging:
                    self.frame_idx = 0 
                else:
                    self.current_anim = "AnimCharacterMoveFinish"
            elif self.current_anim == "AnimCharacterMoveFinish":
                self.current_anim = "AnimMainIdle"
                self.drag_started = self.drag_released = self.pending_drag = False
            else:
                next_state = self.engine.get_next_state(self.current_anim)
                if self.pending_drag and next_state == "AnimMainIdle":
                    self.start_drag_animation()
                    return
                else:
                    self.current_anim = next_state
        
        self.timer.start(frame['delay'])

    def mousePressEvent(self, event):
        if event.button() == Qt.LeftButton:
            pos = event.pos()
            pixmap = self.label.pixmap()
            if pixmap:
                img = pixmap.toImage()
                if img.pixelColor(pos).alpha() < 50:
                    event.ignore()
                    return
            
            self.old_pos = event.globalPos()
            self.is_dragging = True
            self.drag_released = False
            
            if self.is_on_long_frame():
                self.start_drag_animation()
            elif self.is_looping_idle():
                self.engine.loops_left = 0
                self.pending_drag = True
            elif self.current_anim in ["AnimCharacterMoveStart", "AnimCharacterMoving", "AnimCharacterMoveFinish"]:
                pass
            else:
                self.pending_drag = True

    def mouseMoveEvent(self, event):
        if self.old_pos:
            delta = event.globalPos() - self.old_pos
            self.move(self.x() + delta.x(), self.y() + delta.y())
            self.old_pos = event.globalPos()

    def mouseReleaseEvent(self, event):
        if event.button() == Qt.LeftButton:
            self.old_pos = None
            self.is_dragging = False
            self.drag_released = True
            
            if self.current_anim == "AnimCharacterMoving":
                self.current_anim = "AnimCharacterMoveFinish"
                self.frame_idx = 0
                self.timer.stop()
                self.update_frame()
            elif self.pending_drag:
                self.pending_drag = False
                self.drag_released = False

if __name__ == "__main__":
    app = QApplication(sys.argv)
    
    # Чтобы программа не закрывалась сама по себе, 
    # а только через кнопку в трее или QApplication.quit()
    app.setQuitOnLastWindowClosed(False)
    
    window = ChomikWindow()
    sys.exit(app.exec_())
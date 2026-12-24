import sys
import time
from pathlib import Path
import pygame

ASSETS = Path(__file__).resolve().parent.parent / "APP" / "assets"


def get_all_animations(base_dir: Path = ASSETS):
    cfg_path = base_dir / "anims.cfg"
    if not cfg_path.exists():
        return {}

    animations = {}
    current_anim = None
    
    with open(cfg_path, "r", encoding="utf-8") as f:
        for line in f:
            line = line.strip()
            if not line or line.startswith("#"):
                continue
            
            # If line starts with Anim, it's a header
            if line.startswith("Anim"):
                current_anim = line
                animations[current_anim] = 0
            # If it's a hamster file, increment count for current header
            elif line.startswith("hamster_") and current_anim:
                animations[current_anim] += 1
    return animations

def load_animation(anim_name: str, base_dir: Path = ASSETS):
    cfg_path = base_dir / "anims.cfg"
    if not cfg_path.exists():
        print("Ошибка: Файл anims.cfg не найден!")
        return []

    frames = []
    reading = False

    with open(cfg_path, "r", encoding="utf-8") as f:
        for line in f:
            line = line.strip()
            if not line or line.startswith("#"):
                continue

            if line == anim_name:
                reading = True
                continue
            elif reading and line.startswith("Anim"):
                break # Reached next animation block

            if reading and line.startswith("hamster_"):
                parts = line.split()
                filename = parts[0]
                filepath = base_dir / filename

                if filepath.exists():
                    try:
                        # Load image - display MUST be initialized before this
                        surf = pygame.image.load(str(filepath)).convert_alpha()
                        frames.append(surf)
                    except Exception as e:
                        print(f"Ошибка загрузки {filename}: {e}")
                else:
                    print(f"Файл не найден: {filename}")

    return frames

def main():
    base_path = ASSETS
    
    # Check if user provided an animation name
    if len(sys.argv) < 2:
        print("--- Доступные анимации ---")
        anims = get_all_animations(base_path)
        if not anims:
            print("Анимации не найдены в anims.cfg")
        for name, count in anims.items():
            print(f"{name} - {count}")
        print("\nИспользование: python viewer.py <ИмяАнимации>")
        return

    anim_name = sys.argv[1]

    # INITIALIZE PYGAME FIRST
    pygame.init()
    
    # We MUST set a video mode before loading images that use convert_alpha()
    screen = pygame.display.set_mode((800, 600), pygame.RESIZABLE)
    pygame.display.set_caption(f"Chomik Viewer — {anim_name}")

    print(f"Загружаю анимацию: {anim_name}...")
    frames = load_animation(anim_name, base_path)

    if not frames:
        print(f"Ошибка: Кадры для '{anim_name}' не найдены или пусты.")
        pygame.quit()
        return

    # Resize window to fit the animation
    w, h = frames[0].get_size()
    screen = pygame.display.set_mode((w + 100, h + 100), pygame.RESIZABLE)

    clock = pygame.time.Clock()
    frame_idx = 0
    fps = 12
    last_time = time.time()
    paused = False
    running = True

    print(f"Загружено {len(frames)} кадров. Пробел - Пауза, Стрелки - Перемотка.")

    while running:
        for event in pygame.event.get():
            if event.type == pygame.QUIT:
                running = False
            elif event.type == pygame.KEYDOWN:
                if event.key == pygame.K_ESCAPE:
                    running = False
                elif event.key == pygame.K_SPACE:
                    paused = not paused
                elif event.key == pygame.K_RIGHT:
                    frame_idx = (frame_idx + 1) % len(frames)
                elif event.key == pygame.K_LEFT:
                    frame_idx = (frame_idx - 1) % len(frames)

        if not paused and (time.time() - last_time) > (1.0 / fps):
            frame_idx = (frame_idx + 1) % len(frames)
            last_time = time.time()

        screen.fill((30, 30, 30))
        
        current = frames[frame_idx]
        x = (screen.get_width() - current.get_width()) // 2
        y = (screen.get_height() - current.get_height()) // 2
        screen.blit(current, (x, y))

        # UI Info
        font = pygame.font.SysFont("Arial", 16)
        txt = font.render(f"{anim_name} | {frame_idx+1}/{len(frames)}", True, (200, 200, 200))
        screen.blit(txt, (10, screen.get_height() - 30))
        
        if paused:
            p_txt = font.render("PAUSED", True, (255, 100, 100))
            screen.blit(p_txt, (10, 10))

        pygame.display.flip()
        clock.tick(60)

    pygame.quit()

if __name__ == "__main__":
    main()

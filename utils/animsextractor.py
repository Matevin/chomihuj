import os

def extract_jpegs(filename):
    if not os.path.exists('output'):
        os.makedirs('output')
        
    with open(filename, 'rb') as f:
        data = f.read()
    
    start_marker = b'\xff\xd8\xff'
    end_marker = b'\xff\xd9'
    
    count = 0
    start_pos = data.find(start_marker)
    
    while start_pos != -1:
        end_pos = data.find(end_marker, start_pos)
        if end_pos != -1:
            # Вырезаем кусок от начала до конца маркера
            jpg_data = data[start_pos : end_pos + 2]
            with open(f'output/image_{count:04d}.jpg', 'wb') as out:
                out.write(jpg_data)
            count += 1
            # Ищем следующий файл
            start_pos = data.find(start_marker, end_pos)
        else:
            break
            
    print(f"Готово! Извлечено файлов: {count}")

# Замени 'assets.dat' на имя твоего файла
extract_jpegs('pacidle9.anim')
if sensor_available("GPS"):
    set_label("GPS: данные доступны")
    log(sensor_value("GPS", "y"))
else:
    set_label("GPS: ожидание")
    log("Ожидание GPS")

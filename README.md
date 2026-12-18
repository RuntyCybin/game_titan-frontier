# CYBIN · Frontera de Titanio

Prototipo jugable de RTS 3D en **Godot 4.7.2 .NET y C#**, con un campo de batalla industrial y dos facciones. Inspirado en la producción y el control táctico de Command & Conquer y en la estética de ejércitos mecanizados de Ashes of the Singularity y Planetary Annihilation. Todos los modelos y el escenario son escenas editables con geometría propia; no necesita assets externos.

## Ejecutar

1. Instala **Godot 4.7.2 .NET** y el **SDK .NET 10** (son las versiones utilizadas en este equipo).
2. Importa `project.godot` en Godot.
3. Pulsa **Compilar** y después **F5** para abrir el menú principal. Selecciona un mapa y pulsa **Iniciar escaramuza**. **F6** sobre una escena de partida permite probar ese mapa directamente.

También puedes compilar con `dotnet build` y ejecutar `godot --path .` si Godot está en el PATH. La primera restauración necesita los paquetes Godot de NuGet o la carpeta `GodotSharp/Tools/nupkgs` incluida con Godot .NET: `dotnet build --source "RUTA_A_GODOT/GodotSharp/Tools/nupkgs"`.

## Menú y mapas

El proyecto arranca en **Scenes/UI/MainMenu.tscn**. Hay tres escenarios disponibles:

| Mapa | Distribución | Escena de partida |
| --- | --- | --- |
| Frontera de Titanio | Zona industrial con carreteras, caminos de tierra, bosques y rocas; 320 × 320 m; 5 depósitos; bases al suroeste y noreste | `Scenes/Main.tscn` |
| Cuenca de Ámbar | Llanura desértica con carreteras de tierra y cactus; 320 × 320 m; 7 depósitos; bases al oeste y este, con recursos al norte y sur | `Scenes/AmberSkirmish.tscn` |
| Valle Esmeralda | Pradera verde con bosques y caminos; 640 × 640 m (el doble que los otros); 15 depósitos; bases al oeste y este | `Scenes/EmeraldSkirmish.tscn` |

Las vistas tácticas del menú leen las posiciones de bases y depósitos de las escenas reales. Selecciona una tarjeta y pulsa **Iniciar escaramuza**. El menú admite navegación con Tab y activación con Enter/Espacio. **Salir** cierra el juego.

Desde **Esc → Volver al menú**, o al finalizar una partida, puedes elegir otro mapa. Reiniciar conserva el mapa actual y reinicia recursos, unidades y producción. Volver al menú descarta la partida; la selección del mapa se recuerda mientras el juego sigue abierto.

El nuevo terreno es editable en `Scenes/Maps/AmberBasin.tscn`; su configuración inicial de unidades y cámara está en `Scenes/AmberSkirmish.tscn`. El menú también es una escena editable con controles nativos de Godot.

## Primera partida

En Frontera de Titanio comienzas al suroeste y el enemigo ocupa el noreste; en Cuenca de Ámbar empiezas al oeste y el enemigo al este. En ambos mapas dispones de un centro de mando, un extractor y cuatro vehículos. **Destruye su centro de mando para ganar; perder el tuyo termina la partida.** Ambos centros de mando tienen defensas automáticas.

Empiezas con 4000 monedas y recibes 20 por segundo, más 60 por cada extractor activo. Cada depósito contiene 100 000 monedas en total: los extractores (de ambos bandos) las van agotando y un depósito vacío deja de producir. Fabrica un Truck, llévalo cerca de los depósitos turquesa y construye extractores para ampliar la economía. La primera oleada llega tras 55 segundos; las siguientes aumentan en tamaño y frecuencia. Destruir un vehículo enemigo te da el 10 % de su coste. Puedes atacar directamente la base enemiga.

| Control | Acción |
| --- | --- |
| Clic izquierdo / arrastrar | Seleccionar unidad / grupo |
| Mayús + selección | Añadir unidades |
| Clic derecho | Mover en formación o atacar enemigo. En el suelo, cuatro flechas se cierran sobre el punto con un anillo que se estrecha (turquesa al mover, rojo al avanzar atacando) |
| F, después clic izquierdo | Avanzar atacando enemigos encontrados |
| X | Detener movimiento y cancelar objetivo; mantiene defensa automática |
| WASD / flechas | Desplazar cámara |
| Rueda | Zoom |
| Botón central + arrastrar | Hacia los lados: girar la cámara 360° · Arriba / abajo: inclinarla, desde 20° sobre el suelo hasta vista cenital (90°) |
| RePág / AvPág | Inclinar la cámara hacia el horizonte / hacia vista cenital |
| Espacio | Centrar cámara en tu base |
| Tab | Seleccionar todos tus vehículos |
| Ctrl + 1–5 / 1–5 | Guardar / recuperar grupo |
| Seleccionar un centro de mando → botón de vehículo, o Q / E / T / L / V / R | Producir Humvee / Abrams / Puma / Leopard / Truck / artillería (el panel y las teclas solo funcionan con un centro de mando seleccionado) |
| Seleccionar un aeropuerto → botón F-35 o F-22 | Fabricar un caza (máximo 5 por aeropuerto, contando los que están en cola) |
| Seleccionar Truck → botón de edificio | Construir extractor o centro de mando (ver «Construcción con el Truck») |
| Seleccionar un centro de mando + clic derecho | Fijar su punto de reunión: los vehículos nuevos van allí. Sobre un enemigo, lo atacan al salir (el Truck solo se desplaza). Clic derecho sobre el propio centro de mando lo elimina |
| Vehículos seleccionados + clic derecho sobre un taller | Llevarlos al taller: el primero aparca en la plataforma para repararse y mejorarse (ver «Taller») |
| Doble clic derecho sobre un centro de mando propio | Convertirlo en principal: los vehículos nuevos salen de él |
| Esc / clic derecho | Cancelar orden de ataque o construcción |
| Esc sin orden pendiente | Pausar / continuar |
| Clic izquierdo / derecho en minimapa | Mover cámara / ordenar desplazamiento |

La interfaz también ofrece botones de producción, pausa y reinicio. Límite: 60 vehículos del jugador, incluyendo unidades en producción; cola máxima de 8.

| Unidad | Coste | Tiempo | Papel |
| --- | --- | --- | --- |
| Humvee | 300 | 4 s | Vehículo ligero con ametralladora; rápido, explora y permite expandirse |
| Abrams | 1000 | 7 s | Blindado resistente para el frente |
| Leopard | 1500 | 8 s | Carro de combate pesado con cañón de gran calibre |
| Truck | 800 | 6 s | Constructor desarmado: levanta extractores y centros de mando |

**Terreno.** Los árboles, los cactus y las rocas del mapa son obstáculos sólidos: los vehículos no los atraviesan, los rodean buscando una ruta y, si mandas uno sobre un árbol o una roca, se detiene justo al lado. Los cazas pasan por encima.

### Construcción con el Truck

Los edificios solo se construyen con un Truck. Selecciona un Truck (clic sobre él) y aparece el panel **CONSTRUCCIÓN** sobre la barra inferior, con **Extractor** (1000 monedas, 8 s), **Centro de mando** (5000 monedas, 20 s), **Estación eléctrica** (800 monedas, 10 s), **Aeropuerto** (3000 monedas, 15 s), **Torre defensora** (1200 monedas, 10 s), **Torre de misiles** (2000 monedas, 14 s) y **Taller** (1500 monedas, 12 s). Al pulsar un botón se paga y empieza la cuenta atrás; cada Truck construye de uno en uno. Al terminar aparece el cartel **READY** sobre el botón: púlsalo y coloca el edificio en el mapa con un clic (Esc o clic derecho cancelan sin perder la obra). El Truck tiene un radio de construcción de 13 m, el mismo alcance que el Abrams: al seleccionarlo, o mientras colocas su edificio, se ve ese círculo a su alrededor. El extractor debe ir sobre un depósito libre dentro de ese radio; el resto, en terreno libre dentro de ese radio, fuera de los depósitos y a más de 11 m de otro edificio (15 m si uno de los dos es un aeropuerto; 7 m si uno es una torre). Si el Truck muere durante la obra, se pierde. Perder un centro de mando solo es derrota si no te queda ninguno.

**Energía.** La barra vertical de la derecha muestra la energía consumida sobre la capacidad disponible: 100 % de base más 30 % por cada estación eléctrica en pie. Cada edificio propio consume mientras esté en pie: centro de mando 15 %, aeropuerto 10 %, extractor 5 %, torre defensora 5 %, torre de misiles 10 % y taller 5 % (al empezar, 20 %); la estación eléctrica no consume. Si destruyen una estación, la capacidad baja y la barra puede quedar en rojo, pero los edificios siguen funcionando. Una obra en curso reserva su consumo (tramo translúcido) desde que se paga. Si un edificio no cabe en la energía libre, el Truck no puede empezarlo y no se cobra. Al destruirse un edificio, su energía se libera. La barra pasa a ámbar desde el 80 % y a rojo al llegar al 100 %.

**Aeropuerto y cazas.** Selecciona un aeropuerto propio para fabricar cazas: **F-35** (2500 monedas, 12 s) y **F-22** (3500 monedas, 15 s; el más rápido). Los cazas disparan misiles guiados, con la misma estela de humo y explosión que los de la torre de misiles. El F-35 lleva 6 misiles de 50 de daño (el doble que el Abrams) con 10 m de alcance; el F-22 lleva 4 de 100 de daño (el cuádruple) con 8 m. Al gastar el último misil, el caza suelta su objetivo y vuelve a su plaza; aparcado, recarga un misil cada 1,5 s. Sin misiles no ataca, aunque se le puede seguir moviendo. Con un solo caza seleccionado, el panel indica los misiles que le quedan. Cada aeropuerto tiene 5 plazas, y los cazas en cola también ocupan plaza. Un caza nuevo aparece aparcado en su plaza; despega al recibir una orden o para defenderse de un enemigo a su alcance. Vuelan a 8 m de altura y pasan por encima de vehículos y edificios. Tras destruir su objetivo vuelven a su plaza; tras una orden de movimiento se quedan sobrevolando ese punto. Si se destruye el aeropuerto, sus cazas siguen en servicio pero ya no tienen dónde volver.

**Torre defensora.** Edificio fijo con una torreta doble que gira hacia su objetivo y dispara sola al enemigo más cercano dentro de su alcance: 13 m, el mismo que el Abrams. Hace 30 de daño cada 1,1 s y tiene 900 de vida. Al colocarla, el círculo de la vista previa muestra su alcance; al seleccionarla, se ve el mismo círculo alrededor.

**Torre de misiles.** Edificio fijo con dos lanzadores que giran hacia el objetivo. Cada 3 s lanza un misil guiado contra el enemigo más cercano a menos de 18 m. El misil persigue a su objetivo y deja una estela de humo de 5 m. Al impactar en el blindaje hace 75 de daño, el triple de un disparo del Abrams, con destello de luz, bola de fuego, chispas, metralla, humo oscuro que sube, onda expansiva en el suelo y una marca de quemado que se desvanece en unos segundos. Si el objetivo muere antes, el misil estalla donde lo vio por última vez sin hacer daño. Tiene 800 de vida.

**Taller.** Edificio con una plataforma en la que cabe cualquier vehículo terrestre, bajo un pórtico con grúa. Con vehículos seleccionados, clic derecho sobre el taller: el primero de la columna aparca en el centro de la plataforma (los vehículos pueden pasar por encima; no los empuja como otros edificios). Mientras un vehículo está parado en la plataforma, si está dañado se repara poco a poco, un 5 % de su vida por segundo, con chispas de soldadura y la luz de la grúa parpadeando. Al seleccionar el taller o el vehículo aparcado se abre el menú **TALLER**, que muestra el estado de la reparación y dos mejoras; cada vehículo solo puede llevar una:

| Mejora | Coste | Daño | Cadencia | Alcance |
|---|---|---|---|---|
| Torreta metralleta | 600 | 6 por disparo | 0,3 s | 10 m |
| Torreta de misiles | 1200 | 50 por misil (doble que el Abrams) | 4 s | 14 m |

La torreta se monta en el techo del vehículo y dispara sola al enemigo más cercano a su alcance (o al objetivo del vehículo, si está a tiro), también mientras se mueve y además de su arma propia. Así, incluso un Truck puede armarse. Los misiles de la torreta son los mismos misiles guiados de la torre, con su estela y su explosión. El nombre de la mejora aparece junto al del vehículo al seleccionarlo. El taller tiene 1000 de vida.

| Puma | 600 | 5 s | Vehículo de combate de infantería: ágil y económico |
| Artillería | 2000 | 10 s | Largo alcance y daño de área; necesita protección |

## Editar visualmente en Godot

Abre `Scenes/Main.tscn`: el mapa, los depósitos, la cámara y las diez entidades iniciales se ven directamente en la vista 3D. Si ya estaba abierta durante la conversión, acepta recargar los archivos modificados externamente o cierra y vuelve a abrir la escena. Compila C# una vez para que aparezcan las propiedades del Inspector.

| Escena | Contenido editable |
| --- | --- |
| `Scenes/Units/Humvee.tscn` | Humvee |
| `Scenes/Units/Abrams.tscn` | Abrams |
| `Scenes/Units/Artillery.tscn` | Artillería |
| `Scenes/Buildings/Headquarters.tscn` | Centro de mando |
| `Scenes/Buildings/Extractor.tscn` | Extractor |
| `Scenes/Units/Truck.tscn` | Truck constructor |
| `Scenes/Maps/TitaniumFrontier.tscn` | Suelo, carretera, rocas, iluminación y posiciones de depósitos |
| `Scenes/Maps/EmeraldValley.tscn` | Mapa verde con árboles (`Tree.tscn`) y 15 depósitos; su tamaño se declara con `MapSize` en `Scenes/EmeraldSkirmish.tscn` |
| `Scenes/Maps/Cactus.tscn` | Cactus (saguaro) del desierto de la Cuenca de Ámbar; los vehículos lo rodean como a los árboles |
| `Scenes/Maps/TitaniumDeposit.tscn` | Modelo compartido de los depósitos |

Selecciona la raíz de una unidad o edificio para editar **Team**, **Max Health**, **Speed**, **Range**, **Damage**, **Fire Interval** y **Radius** en el Inspector. Las estadísticas se leen de la escena; ya no se sustituyen por valores fijos al iniciar. Activa **Editor Preview → Preview Attack Range** para ver el círculo tenue y ajustar **Range** visualmente. Esta opción solo previsualiza el alcance en el editor: durante la partida aparece al seleccionar el vehículo.

Dentro de **Body** puedes mover o cambiar las mallas de casco, torreta, cañón y otros componentes. Los componentes con metadato `team_role` reciben los colores de facción automáticamente. El indicador `AttackRange` permite ajustar el material (por ejemplo, su opacidad); su radio se controla con **Range**. Conserva los nodos `Body`, `SelectionRing` y `AttackRange`, utilizados por el script.

Edita una escena de unidad para cambiar todas sus instancias, incluidas las que se produzcan después. Para modificar solo un vehículo inicial, selecciona su instancia en `Main.tscn` y cambia sus propiedades allí. Puedes duplicar unidades iniciales como hijos directos de `Battlefield` y moverlas; la partida las registra automáticamente. Mantén un centro de mando por equipo. Para mover o duplicar depósitos, edita los hijos de `Deposits` en la escena del mapa. La partida lee esas posiciones al arrancar. El tamaño jugable lo fija la propiedad `MapSize` del nodo `Battlefield` de cada escena: 240 × 240 m en Frontera de Titanio y Cuenca de Ámbar, 480 × 480 m en Valle Esmeralda.

Los cambios en escenas se ven en el editor al guardarlos; los cambios en código C# requieren compilar. Reinicia la partida para aplicar cambios a una partida nueva. La interfaz y los efectos temporales de disparos siguen creándose al ejecutar.

## Código

- `Scripts/Battlefield.cs`: registro de entidades y depósitos de la escena, economía, producción mediante PackedScene, órdenes, grupos, oleadas y estado de partida.
- `Scripts/CombatEntity.cs`: estadísticas, vehículos y edificios, movimiento con separación local, esquiva de obstáculos, adquisición de objetivos y salud.
- `Scripts/NavGrid.cs`: rejilla de paso para vehículos terrestres a partir de árboles, cactus y rocas, con búsqueda de rutas A* que los rodean.
- `Scripts/BattleHud.cs`: interfaz, minimapa interactivo, selección, barras de salud y pausa.
- `Scripts/Visuals.cs`: primitivas, materiales y anillos de selección.
- `Scripts/MoveMarker.cs`: efecto de las flechas que marcan el destino de una orden de movimiento.
- `Scenes/Main.tscn`: punto de entrada con instancias editables del mapa, los vehículos y edificios iniciales.

## Validación

`dotnet build` verifica C# y los generadores de Godot.

`godot --headless --path . --fixed-fps 60 res://Scenes/Main.tscn -- --smoke-test` ejecuta una partida de prueba de 180 fotogramas, comprueba propiedades sobrescritas en escenas, independencia de materiales y círculos entre instancias, economía inicial, pago de producción, construcción de extractores, rechazo de depósitos ocupados, daño, muerte, movimiento, oleadas, pausa, victoria y derrota. Termina con código 0 si pasa o 1 si falla. Este modo modifica la partida para comprobar los sistemas; no debe usarse para jugar. Sus valores esperados corresponden a la escaramuza original: al cambiar el balance o las unidades iniciales hay que actualizar las comprobaciones.

`godot --path . res://Scenes/Main.tscn -- --capture-preview` genera `preview.png` después de 60 fotogramas y cierra la partida.

La misma prueba de partida se puede ejecutar con `res://Scenes/AmberSkirmish.tscn` para verificar el segundo mapa.

`godot --headless --path . res://Tests/MenuFlow.tscn` verifica selección e inicio de ambos mapas, estado inicial, reinicio en el mismo mapa, vuelta al menú desde pausa y vuelta después de victoria.

`godot --path . -- --capture-menu` genera `menu-preview.png` y cierra el menú.

## Alcance de esta versión

Son escaramuzas iniciales en tres mapas planos, con gráficos de primitivas editables y combate instantáneo representado por trazas. La IA envía oleadas y defiende su base; no administra una economía propia. El mapa es visible por completo. El movimiento usa separación local, sin búsqueda de rutas alrededor de obstáculos complejos. Los depósitos se agotan (100 000 monedas cada uno). Los árboles son solo decorativos y no bloquean el paso. No incluye todavía niebla de guerra, audio, guardado, multijugador, campaña, mapas planetarios ni el volumen de unidades de los juegos de referencia.

El siguiente paso natural es incorporar navegación y niebla de guerra, y sustituir los modelos provisionales por assets artísticos.

using System.Security.Cryptography;
using System.Text;
using BrainArena.Domain.Entities;
using BrainArena.Domain.Enums;

namespace BrainArena.Infrastructure.Data;

/// <summary>
/// Multiple-choice questions with a difficulty score from 3 to 10 (the first 80, in QuestionSeeder, cover 1 to 5).
/// Every question is original. The subjects and the kind of reasoning follow the public guides of the exams of
/// Colombia (ICFES Saber 11), Spain (PAU), Peru (university admission), Argentina (Aprender), Mexico (EXANI-II),
/// Chile (PAES), Brazil (ENEM), the United Kingdom (GCSE) and the United States (SAT), but no exam question is
/// copied: ICFES forbids commercial use of its booklets and Ceneval any reproduction.
/// Scale: 1-2 recall, 3-4 one step, 5-6 end of secondary school, 7-8 university admission, 9-10 its hardest questions.
/// </summary>
public static class LeveledQuestionBank
{
    /// <summary>The right answer is always written first; Build moves it to a fixed but varied position.</summary>
    private sealed record Entry(int Level, string Text, string Right, string[] Wrong, string Explanation);

    public static IReadOnlyList<Question> Build() =>
    [
        .. Build(RoomTopic.Math, Math),
        .. Build(RoomTopic.Geography, Geography),
        .. Build(RoomTopic.Chemistry, Chemistry),
        .. Build(RoomTopic.IcfesGeneral, General)
    ];

    private static IEnumerable<Question> Build(RoomTopic topic, Entry[] entries) => entries.Select((entry, index) =>
    {
        // Both the id and the position come from the text, so every database gets the same bank.
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(entry.Text));
        var position = (index + hash[16]) % 4;
        var options = entry.Wrong.ToList();
        options.Insert(position, entry.Right);
        return new Question
        {
            Id = new Guid(hash.AsSpan(0, 16)),
            Topic = topic,
            Difficulty = entry.Level,
            Text = entry.Text,
            Options = [.. options],
            CorrectOptionIndex = position,
            Explanation = entry.Explanation,
            Language = "es"
        };
    });

    private static readonly Entry[] Math =
    [
        new(3, "En una tienda, 3 cuadernos iguales cuestan $12.000. ¿Cuánto cuestan 5 cuadernos?", "$20.000", ["$15.000", "$18.000", "$24.000"], "Cada cuaderno cuesta 12.000 ÷ 3 = 4.000, y 5 × 4.000 = 20.000."),
        new(3, "¿Qué porcentaje de 80 representa 20?", "25 %", ["20 %", "40 %", "60 %"], "20 ÷ 80 = 0,25, es decir, el 25 %."),
        new(3, "¿Cuál es el promedio de 4, 7, 9 y 12?", "8", ["7", "9", "10"], "La suma es 32 y hay 4 números: 32 ÷ 4 = 8."),
        new(3, "Una receta para 4 personas lleva 300 g de arroz. ¿Cuánto arroz se necesita para 6 personas?", "450 g", ["400 g", "500 g", "600 g"], "Son 75 g por persona, y 75 × 6 = 450 g."),
        new(3, "¿Cuánto es 3/4 + 1/8?", "7/8", ["4/12", "1/2", "5/8"], "3/4 equivale a 6/8, y 6/8 + 1/8 = 7/8."),

        new(4, "Si 2x − 3 = 11, ¿cuánto vale x?", "7", ["4", "6", "8"], "2x = 14, así que x = 7."),
        new(4, "Al lanzar un dado común, ¿cuál es la probabilidad de sacar un número mayor que 4?", "1/3", ["1/2", "1/6", "2/3"], "Sirven el 5 y el 6: 2 de 6 casos, que es 1/3."),
        new(4, "Un celular de $800.000 sube de precio un 15 %. ¿Cuánto cuesta ahora?", "$920.000", ["$815.000", "$880.000", "$950.000"], "El 15 % de 800.000 es 120.000, y 800.000 + 120.000 = 920.000."),
        new(4, "Un automóvil recorre 150 km en 2 horas y media. ¿Cuál es su velocidad promedio?", "60 km/h", ["50 km/h", "65 km/h", "75 km/h"], "150 ÷ 2,5 = 60 km/h."),
        new(4, "¿Cuál es la mediana de los datos 3, 9, 5, 9 y 7?", "7", ["5", "6,6", "9"], "Ordenados son 3, 5, 7, 9, 9; el del centro es 7."),

        new(5, "Los catetos de un triángulo rectángulo miden 6 cm y 8 cm. ¿Cuánto mide la hipotenusa?", "10 cm", ["9 cm", "12 cm", "14 cm"], "Por el teorema de Pitágoras: √(36 + 64) = √100 = 10."),
        new(5, "En un plano a escala 1:200, una pared mide 4 cm. ¿Cuánto mide en la realidad?", "8 m", ["2 m", "50 m", "80 m"], "4 cm × 200 = 800 cm, que son 8 m."),
        new(5, "¿Cuál expresión es igual a 2³ × 2⁴?", "2⁷", ["2¹²", "4⁷", "4¹²"], "Al multiplicar potencias de igual base se suman los exponentes: 3 + 4 = 7."),
        new(5, "Seis obreros terminan una obra en 10 días. Al mismo ritmo, ¿cuántos días tardarían 4 obreros?", "15", ["8", "12", "14"], "La obra equivale a 60 días de trabajo, y 60 ÷ 4 = 15."),
        new(5, "La suma de tres números enteros consecutivos es 72. ¿Cuál es el mayor?", "25", ["23", "24", "26"], "El del medio es 72 ÷ 3 = 24, así que son 23, 24 y 25."),

        new(6, "Un precio sube un 20 % y después baja un 20 %. ¿Cómo queda frente al precio inicial?", "4 % más bajo", ["Igual", "2 % más bajo", "4 % más alto"], "1,20 × 0,80 = 0,96: queda en el 96 % del precio inicial."),
        new(6, "Una bolsa tiene 3 bolas rojas y 2 azules. Se sacan dos sin devolverlas. ¿Cuál es la probabilidad de que ambas sean rojas?", "3/10", ["1/5", "9/25", "3/5"], "3/5 × 2/4 = 6/20 = 3/10."),
        new(6, "¿Cuál es la pendiente de la recta que pasa por (1, 3) y (3, 7)?", "2", ["1/2", "3", "4"], "(7 − 3) ÷ (3 − 1) = 4 ÷ 2 = 2."),
        new(6, "¿A qué expresión es igual (x + 3)²?", "x² + 6x + 9", ["x² + 9", "x² + 3x + 9", "x² + 6x + 6"], "El cuadrado de una suma es x² + 2·3·x + 3²."),
        new(6, "Si se duplica el lado de un cuadrado, ¿qué pasa con su área?", "Se multiplica por 4", ["Se duplica", "Se multiplica por 8", "Aumenta en 4 unidades"], "(2L)² = 4L²: el área se multiplica por 4."),

        new(7, "¿De cuántas maneras se pueden sentar 5 personas en una fila de 5 sillas?", "120", ["20", "25", "60"], "5 × 4 × 3 × 2 × 1 = 120."),
        new(7, "¿Cuáles son las soluciones de x² − 5x + 6 = 0?", "2 y 3", ["−2 y −3", "−1 y 6", "1 y 5"], "Se factoriza como (x − 2)(x − 3) = 0."),
        new(7, "Si x + y = 10 y x − y = 4, ¿cuánto vale x · y?", "21", ["14", "24", "40"], "Sumando las ecuaciones, x = 7 e y = 3; 7 × 3 = 21."),
        new(7, "En un triángulo rectángulo, el cateto opuesto a un ángulo mide 3 y la hipotenusa mide 5. ¿Cuánto vale el coseno de ese ángulo?", "4/5", ["3/4", "3/5", "5/4"], "El otro cateto mide 4, y el coseno es cateto adyacente entre hipotenusa: 4/5."),
        new(7, "El promedio de 4 notas es 3,5. ¿Qué quinta nota hace falta para que el promedio sea 3,8?", "5,0", ["4,1", "4,4", "4,6"], "Se necesita una suma de 19 y ya hay 14: faltan 5,0."),

        new(8, "¿Cuánto vale log₂ 32 + log₃ 9?", "7", ["8", "10", "14"], "2⁵ = 32 y 3² = 9, así que 5 + 2 = 7."),
        new(8, "El radio de un cilindro se duplica y su altura se reduce a la mitad. ¿Qué pasa con su volumen?", "Se duplica", ["Queda igual", "Se cuadruplica", "Se reduce a la mitad"], "El radio está al cuadrado: 2² × 1/2 = 2."),
        new(8, "En un grupo de 30 estudiantes, 18 practican fútbol, 15 baloncesto y 7 ambos. ¿Cuántos no practican ninguno?", "4", ["3", "7", "11"], "Practican alguno 18 + 15 − 7 = 26, y 30 − 26 = 4."),
        new(8, "¿Cuál es el valor mínimo de f(x) = x² − 4x + 7?", "3", ["−4", "2", "7"], "f(x) = (x − 2)² + 3, que vale como mínimo 3."),
        new(8, "¿Cuántos comités de 3 personas se pueden formar con un grupo de 7?", "35", ["21", "210", "343"], "El orden no importa: (7 × 6 × 5) ÷ (3 × 2 × 1) = 35."),

        new(9, "¿Cuál es la suma de los primeros 50 números enteros positivos?", "1.275", ["1.225", "1.250", "2.550"], "50 × 51 ÷ 2 = 1.275."),
        new(9, "¿Para qué valores de k tiene x² + kx + 9 = 0 una única solución real?", "6 y −6", ["Solo 6", "3 y −3", "Solo 36"], "El discriminante debe ser cero: k² − 36 = 0."),
        new(9, "Se lanza una moneda equilibrada 4 veces. ¿Cuál es la probabilidad de obtener al menos una cara?", "15/16", ["1/16", "1/2", "3/4"], "Solo falla si salen cuatro sellos: 1 − (1/2)⁴ = 15/16."),
        new(9, "Si sen θ = 5/13 y θ está en el segundo cuadrante, ¿cuánto vale cos θ?", "−12/13", ["−5/12", "8/13", "12/13"], "cos² θ = 1 − 25/169 = 144/169, y en el segundo cuadrante el coseno es negativo."),
        new(9, "Una llave llena un tanque en 3 horas y otra en 6 horas. ¿Cuánto tardan las dos juntas?", "2 horas", ["3 horas", "4,5 horas", "9 horas"], "Por hora llenan 1/3 + 1/6 = 1/2 del tanque: tardan 2 horas."),

        new(10, "¿Cuánto vale la derivada de f(x) = x³ − 5x en x = 2?", "7", ["−2", "1", "12"], "f′(x) = 3x² − 5, y 3 × 4 − 5 = 7."),
        new(10, "¿Cuánto vale la suma infinita 1 + 1/3 + 1/9 + 1/27 + …?", "3/2", ["4/3", "2", "Crece sin límite"], "Es una serie geométrica de razón 1/3: 1 ÷ (1 − 1/3) = 3/2."),
        new(10, "De 100 personas, 10 están enfermas. Una prueba da positivo en 9 de las 10 enfermas y en 9 de las 90 sanas. Si alguien da positivo, ¿qué probabilidad tiene de estar enfermo?", "50 %", ["10 %", "81 %", "90 %"], "Hay 18 positivos y solo 9 están enfermos: 9 ÷ 18 = 50 %."),
        new(10, "¿Cuál es la cifra de las unidades de 7²⁰²⁶?", "9", ["1", "3", "7"], "Las unidades se repiten cada cuatro potencias: 7, 9, 3, 1. Como 2026 deja residuo 2 al dividir entre 4, es 9."),
        new(10, "¿A qué valor se acerca (x² − 9)/(x − 3) cuando x se acerca a 3?", "6", ["0", "3", "No se acerca a ningún valor"], "Para x ≠ 3 la expresión es x + 3, que se acerca a 6."),

        new(3, "Un tren sale a las 9:45 y llega a las 13:20. ¿Cuánto dura el viaje?", "3 h 35 min", ["3 h 25 min", "4 h 25 min", "4 h 35 min"], "De 9:45 a 12:45 hay 3 horas, y hasta las 13:20 faltan 35 minutos."),
        new(3, "Un grifo gotea 5 mL por minuto. ¿Cuánta agua pierde en 2 horas?", "600 mL", ["100 mL", "300 mL", "1.200 mL"], "2 horas son 120 minutos, y 120 × 5 = 600 mL."),
        new(4, "¿Cuál es el máximo común divisor de 24 y 36?", "12", ["6", "8", "72"], "12 divide a los dos y no hay un número mayor que lo haga."),
        new(4, "¿Cuál de estos números cumple 3x + 2 > 14?", "5", ["2", "3", "4"], "x debe ser mayor que 4; con x = 4 da exactamente 14."),
        new(5, "¿Qué número sigue en la serie 2, 6, 12, 20, 30, …?", "42", ["36", "40", "44"], "Las diferencias son 4, 6, 8, 10 y luego 12: 30 + 12 = 42."),
        new(5, "¿Cuánto mide, más o menos, una circunferencia de 7 cm de radio? (π ≈ 22/7)", "44 cm", ["22 cm", "49 cm", "154 cm"], "2 × 22/7 × 7 = 44 cm; 154 sería el área en cm²."),
        new(6, "¿Cuánto es (3,2 × 10⁵) ÷ (1,6 × 10²)?", "2 × 10³", ["1,6 × 10³", "2 × 10⁷", "5,12 × 10⁷"], "3,2 ÷ 1,6 = 2, y los exponentes se restan: 5 − 2 = 3."),
        new(6, "¿Cuánto mide cada ángulo interior de un hexágono regular?", "120°", ["60°", "108°", "135°"], "Suman (6 − 2) × 180° = 720°, y 720° ÷ 6 = 120°."),
        new(7, "Se invierte $1.000.000 al 10 % anual con interés compuesto. ¿Cuánto hay después de 2 años?", "$1.210.000", ["$1.100.000", "$1.200.000", "$1.220.000"], "El segundo año también gana interés lo ganado: 1.000.000 × 1,1 × 1,1."),
        new(7, "¿Cuánto mide un ángulo inscrito en una circunferencia si abarca un diámetro?", "90°", ["45°", "60°", "180°"], "El ángulo inscrito es la mitad del arco, y el arco mide 180°."),
        new(7, "Una población de 100 bacterias se duplica cada 3 horas. ¿Cuántas hay a las 12 horas?", "1.600", ["400", "800", "1.200"], "Se duplica 4 veces: 100 × 2⁴ = 1.600."),
        new(8, "A todos los datos de un grupo se les suma 5. ¿Qué pasa con la desviación estándar?", "No cambia", ["Aumenta en 5", "Aumenta en 25", "Se multiplica por 5"], "Todos se mueven igual, así que siguen igual de separados."),
        new(8, "¿Para qué valor de k no tiene solución el sistema x + 2y = 3, 2x + ky = 8?", "4", ["−4", "1", "2"], "Con k = 4 las rectas son paralelas: 2x + 4y no puede valer 6 y 8 a la vez."),
        new(9, "En una distribución normal, ¿qué porcentaje de los datos está a menos de 2 desviaciones estándar de la media?", "Cerca del 95 %", ["Cerca del 50 %", "Cerca del 68 %", "Cerca del 99,7 %"], "A 1 desviación está cerca del 68 %, y a 3, cerca del 99,7 %."),
        new(9, "¿Cuál es el residuo de dividir x³ − 2x + 5 entre x − 2?", "9", ["1", "5", "17"], "Por el teorema del residuo basta calcular 2³ − 2 × 2 + 5 = 9."),
        new(10, "Si i² = −1, ¿cuánto vale (1 + i)⁴?", "−4", ["4", "4i", "1"], "(1 + i)² = 2i, y (2i)² = −4."),
        new(10, "¿Cuál es el área bajo la curva y = x² entre x = 0 y x = 3?", "9", ["3", "4,5", "27"], "La integral de x² es x³/3, y 27/3 = 9.")
    ];

    private static readonly Entry[] Geography =
    [
        new(3, "¿Cuál es la capital de Perú?", "Lima", ["Arequipa", "Cusco", "Trujillo"], "Lima es la capital y la ciudad más poblada de Perú."),
        new(3, "¿Cuál es la capital de Argentina?", "Buenos Aires", ["Córdoba", "Mendoza", "Rosario"], "Buenos Aires es la capital de Argentina, a orillas del Río de la Plata."),
        new(3, "¿Con qué país comparte España la mayor parte de la península ibérica?", "Portugal", ["Francia", "Italia", "Marruecos"], "España y Portugal ocupan casi toda la península ibérica."),
        new(3, "¿Qué océano baña las costas de Perú y Chile?", "Pacífico", ["Atlántico", "Índico", "Ártico"], "Ambos países están en la costa occidental de Sudamérica, sobre el Pacífico."),
        new(3, "¿Qué indica la escala de un mapa?", "La relación entre las distancias del mapa y las reales", ["La altura del terreno", "La dirección del norte", "El clima de cada zona"], "Por ejemplo, 1:1.000 significa que 1 cm del mapa son 1.000 cm reales."),

        new(4, "¿Cuál es la capital de Australia?", "Canberra", ["Melbourne", "Perth", "Sídney"], "Canberra es la capital, aunque Sídney y Melbourne son más grandes."),
        new(4, "¿Desde qué línea se empieza a medir la longitud geográfica?", "El meridiano de Greenwich", ["El ecuador", "El trópico de Capricornio", "El círculo polar antártico"], "Greenwich es el meridiano 0; desde el ecuador se mide la latitud."),
        new(4, "¿Qué mar baña la costa este de España?", "Mediterráneo", ["Cantábrico", "Negro", "Del Norte"], "El Mediterráneo baña el este de España; el Cantábrico, el norte."),
        new(4, "¿Qué país de Sudamérica tiene costas en el océano Pacífico y en el mar Caribe?", "Colombia", ["Ecuador", "Perú", "Venezuela"], "Colombia es el único país sudamericano con costas en ambos."),
        new(4, "¿Qué movimiento de la Tierra produce el día y la noche?", "La rotación", ["La traslación", "La precesión", "La deriva de los continentes"], "La Tierra gira sobre su propio eje en unas 24 horas."),

        new(5, "¿Cuál es la causa principal de las estaciones del año?", "La inclinación del eje de la Tierra", ["La distancia entre la Tierra y el Sol", "La rotación diaria", "Las mareas"], "Por la inclinación, cada hemisferio recibe más o menos luz solar durante el año."),
        new(5, "¿Qué lago comparten Perú y Bolivia?", "Titicaca", ["Maracaibo", "Nahuel Huapi", "Poopó"], "El Titicaca está a más de 3.800 metros de altura, en la frontera de ambos países."),
        new(5, "¿Qué región de Argentina es una gran llanura fértil, famosa por su agricultura y ganadería?", "La región pampeana", ["El Chaco", "La Patagonia", "La Puna"], "La llanura pampeana concentra buena parte de la producción agrícola y ganadera del país."),
        new(5, "¿Qué península separa el golfo de México del mar Caribe?", "Yucatán", ["Baja California", "Paraguaná", "La Guajira"], "La península de Yucatán está en el sureste de México."),
        new(5, "¿Qué archipiélago español está frente a la costa noroeste de África?", "Las islas Canarias", ["Las islas Baleares", "Las islas Azores", "Las islas Cíes"], "Las Canarias están en el Atlántico, cerca de Marruecos y el Sahara Occidental."),

        new(6, "¿Qué corriente marina fría favorece la gran riqueza pesquera de Perú?", "La de Humboldt", ["La del Golfo", "La de Brasil", "La de Kuroshio"], "La corriente de Humboldt sube aguas frías con muchos nutrientes."),
        new(6, "¿Qué movimiento de placas formó la cordillera de los Andes?", "Una placa se hunde bajo otra", ["Dos placas se separan", "Dos placas se deslizan de lado", "Una placa gira sobre sí misma"], "La placa de Nazca se hunde bajo la Sudamericana; ese proceso se llama subducción."),
        new(6, "¿Cuál es la montaña más alta de América?", "Aconcagua", ["Chimborazo", "Denali", "Huascarán"], "El Aconcagua, en Argentina, mide unos 6.961 metros."),
        new(6, "¿Cuál es el río más largo de la península ibérica?", "Tajo", ["Duero", "Ebro", "Guadalquivir"], "El Tajo recorre algo más de 1.000 km y desemboca en Lisboa."),
        new(6, "Si en el huso horario UTC son las 12:00, ¿qué hora es en una ciudad con UTC−5?", "07:00", ["05:00", "17:00", "19:00"], "Se restan 5 horas: 12 − 5 = 7."),

        new(7, "Un país tiene 50 millones de habitantes y 500.000 km². ¿Cuál es su densidad de población?", "100 habitantes por km²", ["10 habitantes por km²", "25 habitantes por km²", "1.000 habitantes por km²"], "50.000.000 ÷ 500.000 = 100."),
        new(7, "¿Qué fenómeno consiste en un calentamiento anormal del Pacífico ecuatorial?", "El Niño", ["La Niña", "El monzón", "La corriente del Golfo"], "El Niño altera las lluvias de muchas regiones; La Niña es el enfriamiento."),
        new(7, "¿Qué río forma gran parte de la frontera entre México y Estados Unidos?", "Bravo", ["Balsas", "Colorado", "Usumacinta"], "En Estados Unidos se llama río Grande."),
        new(7, "¿Qué explica mejor que el desierto de Atacama sea tan seco?", "La corriente fría de Humboldt y la barrera de los Andes", ["Su cercanía al polo sur", "Los vientos húmedos del Pacífico", "La erupción frecuente de volcanes"], "El agua fría reduce la lluvia en la costa y los Andes frenan la humedad del este."),
        new(7, "¿Qué proyección de mapa exagera mucho el tamaño de las zonas cercanas a los polos?", "Mercator", ["Gall-Peters", "Mollweide", "Equivalente de Lambert"], "Por eso Groenlandia parece casi tan grande como África, que es unas 14 veces mayor."),
        new(7, "¿Qué ecosistema de alta montaña andina almacena y regula el agua, y tiene en Colombia su mayor extensión?", "El páramo", ["El manglar", "La sabana", "La tundra"], "Los páramos retienen agua que luego alimenta ríos y embalses."),
        new(7, "En un mapa topográfico, ¿qué indican unas curvas de nivel muy juntas?", "Una pendiente fuerte", ["Un terreno plano", "Un lago", "Una zona sin vegetación"], "La altura cambia mucho en poca distancia."),

        new(8, "¿Qué caracteriza la última etapa de la transición demográfica?", "Natalidad y mortalidad bajas", ["Natalidad y mortalidad altas", "Natalidad alta y mortalidad baja", "Natalidad baja y mortalidad muy alta"], "Al final ambas tasas son bajas y la población crece poco o nada."),
        new(8, "Contando sus territorios de ultramar, ¿qué país tiene más husos horarios?", "Francia", ["China", "Estados Unidos", "Rusia"], "Francia tiene 12 por sus islas y territorios; Rusia tiene 11."),
        new(8, "¿Qué gran región de bosque seco comparten Argentina, Paraguay y Bolivia?", "El Gran Chaco", ["La Caatinga", "Los Llanos", "La Mata Atlántica"], "El Gran Chaco es el segundo bosque más grande de Sudamérica, después de la Amazonia."),
        new(8, "¿Qué estrecho une el golfo Pérsico con el golfo de Omán?", "Ormuz", ["Bab el-Mandeb", "Bósforo", "Malaca"], "Por el estrecho de Ormuz pasa buena parte del petróleo del mundo."),
        new(8, "¿Qué dos países de Sudamérica no tienen frontera con Brasil?", "Chile y Ecuador", ["Bolivia y Chile", "Perú y Ecuador", "Uruguay y Chile"], "Brasil limita con todos los demás países de Sudamérica."),
        new(8, "¿Qué país está rodeado por completo por Sudáfrica?", "Lesoto", ["Botsuana", "Malaui", "Namibia"], "Lesoto es un país enclavado: su única frontera es con Sudáfrica."),

        new(9, "¿Cuál es la capital de Kazajistán?", "Astaná", ["Almatý", "Biskek", "Taskent"], "Astaná es la capital desde 1997; antes lo era Almatý."),
        new(9, "¿Cómo se llama el efecto por el que un viento baja cálido y seco tras dejar su humedad al otro lado de una montaña?", "Efecto Foehn", ["Efecto Coriolis", "Efecto invernadero", "Efecto monzón"], "El aire pierde humedad al subir y se calienta al bajar."),
        new(9, "¿Qué indica un índice de Gini cercano a 0?", "Ingresos repartidos de forma muy igualitaria", ["Ingresos concentrados en pocas personas", "Un país con ingresos muy bajos", "Una economía que no crece"], "0 es igualdad total y 1 es desigualdad total; no mide si el país es rico o pobre."),
        new(9, "¿Qué país está aproximadamente en el lado opuesto del planeta a España?", "Nueva Zelanda", ["Chile", "Japón", "Sudáfrica"], "Las antípodas de España caen en Nueva Zelanda y el mar que la rodea."),
        new(9, "¿Cuál de estos países africanos es atravesado por la línea del ecuador?", "Gabón", ["Etiopía", "Ghana", "Nigeria"], "El ecuador pasa por Gabón; los otros tres quedan completamente al norte."),
        new(9, "En el solsticio de junio, ¿sobre qué línea caen los rayos del Sol en vertical al mediodía?", "El trópico de Cáncer", ["El ecuador", "El trópico de Capricornio", "El círculo polar ártico"], "En junio el hemisferio norte está inclinado hacia el Sol."),

        new(10, "Un lugar está a 40° N y 3° O. ¿Qué coordenadas tiene el punto opuesto del planeta?", "40° S, 177° E", ["40° S, 3° E", "40° N, 177° E", "50° S, 177° O"], "Se cambia el hemisferio de la latitud, y la longitud es 180° − 3° = 177° en el lado contrario."),
        new(10, "En la clasificación climática de Köppen, ¿qué código tiene el clima mediterráneo de verano caluroso?", "Csa", ["Aw", "BWh", "Cfa"], "C es templado, s es verano seco y a es verano caluroso."),
        new(10, "¿Cómo se llama el límite entre la corteza y el manto de la Tierra?", "Discontinuidad de Mohorovičić", ["Discontinuidad de Gutenberg", "Discontinuidad de Lehmann", "Discontinuidad de Conrad"], "La de Gutenberg separa el manto del núcleo externo."),
        new(10, "¿Quién propuso el modelo de ciudad que crece en anillos concéntricos alrededor del centro?", "Ernest Burgess", ["Homer Hoyt", "Walter Christaller", "Friedrich Ratzel"], "Burgess lo planteó en los años 1920 al estudiar Chicago; Hoyt propuso sectores."),
        new(10, "¿Cuál es la capital de Burkina Faso?", "Uagadugú", ["Bamako", "Lomé", "Niamey"], "Bamako es la capital de Malí; Lomé, la de Togo, y Niamey, la de Níger."),

        new(3, "¿Cuál es la capital de Brasil?", "Brasilia", ["Río de Janeiro", "Salvador", "São Paulo"], "Brasilia es la capital desde 1960; antes lo era Río de Janeiro."),
        new(3, "¿En qué país están las pirámides de Guiza?", "Egipto", ["México", "Perú", "Sudán"], "Están junto a El Cairo, la capital de Egipto."),
        new(4, "¿Qué río atraviesa Londres?", "Támesis", ["Danubio", "Rin", "Sena"], "El Sena es el río de París."),
        new(4, "¿Qué país de Sudamérica ocupa una franja larga y estrecha entre los Andes y el Pacífico?", "Chile", ["Bolivia", "Ecuador", "Uruguay"], "Chile mide más de 4.000 km de norte a sur."),
        new(5, "¿Qué canal une el mar Mediterráneo con el mar Rojo?", "El canal de Suez", ["El canal de Corinto", "El canal de Kiel", "El canal de Panamá"], "Está en Egipto y evita rodear África."),
        new(5, "¿En qué país está Estambul?", "Turquía", ["Bulgaria", "Grecia", "Irán"], "Estambul tiene una parte en Europa y otra en Asia."),
        new(6, "¿Qué río pasa por Viena, Budapest y Belgrado?", "Danubio", ["Elba", "Rin", "Volga"], "El Danubio atraviesa o bordea diez países y llega al mar Negro."),
        new(6, "¿En qué capa de la atmósfera está la mayor parte del ozono?", "Estratosfera", ["Mesosfera", "Termosfera", "Troposfera"], "Allí el ozono filtra gran parte de los rayos ultravioleta."),
        new(7, "¿Cuál es el lago más profundo del mundo?", "Baikal", ["Superior", "Tanganica", "Titicaca"], "El Baikal, en Rusia, supera los 1.600 metros de profundidad."),
        new(7, "¿Cómo se llama un antiguo valle glaciar inundado por el mar?", "Fiordo", ["Atolón", "Delta", "Meandro"], "Son típicos de Noruega, el sur de Chile y Nueva Zelanda."),
        new(8, "¿Qué bioma de Brasil es una gran sabana, hoy muy afectada por la agricultura?", "El Cerrado", ["La Amazonia", "La Mata Atlántica", "El Pantanal"], "El Cerrado ocupa más de una quinta parte de Brasil."),
        new(8, "¿En qué río está la presa de las Tres Gargantas?", "Yangtsé", ["Amarillo", "Ganges", "Mekong"], "Está en China y es la central hidroeléctrica de mayor potencia del mundo."),
        new(9, "¿Cuál es la capital de Mongolia?", "Ulán Bator", ["Dusambé", "Katmandú", "Pionyang"], "Dusambé es la capital de Tayikistán; Katmandú, la de Nepal, y Pionyang, la de Corea del Norte."),
        new(9, "¿Qué dos países separa en gran parte el paralelo 49° N?", "Canadá y Estados Unidos", ["Corea del Norte y Corea del Sur", "China y Rusia", "Estados Unidos y México"], "En Corea la referencia es el paralelo 38° N."),
        new(10, "¿Qué suelo rojizo, rico en hierro y pobre en nutrientes, es típico del trópico húmedo?", "Laterítico", ["Chernozem", "Loes", "Podzol"], "La lluvia intensa arrastra los nutrientes y deja óxidos de hierro y aluminio."),
        new(10, "¿Cuál es la capital de Bután?", "Timbu", ["Daca", "Malé", "Naipyidó"], "Daca es la capital de Bangladés; Malé, la de Maldivas, y Naipyidó, la de Birmania.")
    ];

    private static readonly Entry[] Chemistry =
    [
        new(3, "¿Qué número indica cuántos protones tiene un átomo?", "El número atómico", ["El número másico", "El número de oxidación", "El número de Avogadro"], "El número atómico es la cantidad de protones e identifica al elemento."),
        new(3, "¿Cuál es la fórmula de la sal de mesa?", "NaCl", ["CaCO₃", "HCl", "KOH"], "La sal de mesa es cloruro de sodio, NaCl."),
        new(3, "¿Cuál de estos es un cambio químico?", "Quemar papel", ["Derretir hielo", "Romper un vidrio", "Cortar madera"], "Al quemarse, el papel se transforma en otras sustancias, como cenizas y gases."),
        new(3, "¿Cómo se llama el paso directo de sólido a gas?", "Sublimación", ["Condensación", "Evaporación", "Fusión"], "El hielo seco, por ejemplo, se sublima sin volverse líquido."),
        new(3, "Una sustancia tiene pH 2. ¿Cómo es?", "Ácida", ["Básica", "Neutra", "Un metal"], "Un pH menor que 7 es ácido."),

        new(4, "¿Qué método es el más sencillo para separar la arena del agua?", "Filtración", ["Cromatografía", "Cristalización", "Imantación"], "La arena no se disuelve y queda atrapada en el filtro."),
        new(4, "Un átomo tiene 11 protones, 12 neutrones y 11 electrones. ¿Cuál es su número másico?", "23", ["11", "22", "34"], "El número másico suma protones y neutrones: 11 + 12 = 23."),
        new(4, "¿Qué partículas hay en el núcleo de un átomo de carbono?", "Protones y neutrones", ["Protones y electrones", "Electrones y neutrones", "Solo electrones"], "Los electrones están alrededor del núcleo."),
        new(4, "¿En qué se convierte un átomo neutro que pierde un electrón?", "En un catión", ["En un anión", "En un isótopo", "En una molécula"], "Al perder carga negativa queda con carga positiva: es un catión."),
        new(4, "¿Qué gas se libera al mezclar vinagre con bicarbonato de sodio?", "Dióxido de carbono", ["Hidrógeno", "Nitrógeno", "Oxígeno"], "Las burbujas que se ven son dióxido de carbono."),

        new(5, "¿Cuál es la masa molar del agua? (H = 1, O = 16)", "18 g/mol", ["10 g/mol", "17 g/mol", "33 g/mol"], "2 × 1 + 16 = 18 g/mol."),
        new(5, "¿En qué se diferencian los isótopos de un mismo elemento?", "En el número de neutrones", ["En el número de protones", "En el símbolo químico", "En el número atómico"], "Tienen los mismos protones, pero distinta cantidad de neutrones."),
        new(5, "¿Qué ley dice que la masa total no cambia en una reacción química?", "Ley de conservación de la masa", ["Ley de Boyle", "Ley de Avogadro", "Ley de las proporciones múltiples"], "La formuló Lavoisier: los átomos solo se reordenan."),
        new(5, "¿Cuál de estas ecuaciones está balanceada?", "2 H₂ + O₂ → 2 H₂O", ["H₂ + O₂ → H₂O", "H₂ + O₂ → 2 H₂O", "2 H₂ + O₂ → H₂O"], "Hay 4 hidrógenos y 2 oxígenos a cada lado."),
        new(5, "¿Qué tipo de enlace une al sodio y al cloro en la sal?", "Iónico", ["Covalente apolar", "Covalente polar", "Metálico"], "El sodio cede un electrón al cloro y los iones se atraen."),

        new(6, "¿Cuántos moles hay en 36 g de agua? (masa molar 18 g/mol)", "2", ["0,5", "18", "648"], "36 ÷ 18 = 2 moles."),
        new(6, "Se disuelven 20 g de sal en 80 g de agua. ¿Cuál es el porcentaje en masa de sal?", "20 %", ["16 %", "25 %", "80 %"], "La solución pesa 100 g, y 20 de esos 100 son sal."),
        new(6, "Un gas ocupa 4 L a 1 atm. Si la presión sube a 2 atm y la temperatura no cambia, ¿qué volumen ocupa?", "2 L", ["1 L", "4 L", "8 L"], "A temperatura constante, al doble de presión, la mitad de volumen (ley de Boyle)."),
        new(6, "¿Qué hace un catalizador en una reacción?", "Disminuye la energía de activación", ["Aumenta la cantidad final de producto", "Se consume por completo", "Cambia los productos de la reacción"], "Acelera la reacción por un camino más fácil y no se consume."),
        new(6, "¿Qué se forma cuando un ácido reacciona con un hidróxido?", "Sal y agua", ["Óxido e hidrógeno", "Ácido y oxígeno", "Metal y agua"], "Es una reacción de neutralización."),

        new(7, "¿Cuál es el elemento más electronegativo?", "Flúor", ["Cloro", "Nitrógeno", "Oxígeno"], "El flúor es el que atrae con más fuerza los electrones de un enlace."),
        new(7, "¿Cuál es la configuración electrónica del oxígeno? (número atómico 8)", "1s² 2s² 2p⁴", ["1s² 2s² 2p⁶", "1s² 2s⁴ 2p²", "1s² 2p⁶"], "Suma 8 electrones, y el nivel s admite como máximo 2."),
        new(7, "En 2 Mg + O₂ → 2 MgO, ¿cuántos moles de MgO se obtienen con 3 moles de Mg y oxígeno de sobra?", "3", ["1,5", "2", "6"], "Por cada mol de Mg se forma un mol de MgO."),
        new(7, "¿Qué grupo de átomos caracteriza a los alcoholes?", "−OH", ["−COOH", "−NH₂", "−CHO"], "El grupo −OH se llama hidroxilo; −COOH es de los ácidos carboxílicos."),
        new(7, "¿Cuál es el número de oxidación del azufre en H₂SO₄?", "+6", ["−2", "+2", "+4"], "2(+1) + S + 4(−2) = 0, entonces S = +6."),

        new(8, "¿Cuál es la molaridad de una solución con 0,5 moles de soluto en 250 mL?", "2 M", ["0,125 M", "0,5 M", "4 M"], "0,5 mol ÷ 0,25 L = 2 mol/L."),
        new(8, "¿Cuál es el pH de una solución de HCl 0,01 M?", "2", ["0,01", "1", "12"], "El HCl es un ácido fuerte: pH = −log(10⁻²) = 2."),
        new(8, "¿Por qué el agua hierve a mayor temperatura que el H₂S?", "Por los puentes de hidrógeno entre sus moléculas", ["Porque su molécula tiene más masa", "Porque sus enlaces son iónicos", "Porque su molécula es apolar"], "Los puentes de hidrógeno son atracciones fuertes que hay que vencer para hervir."),
        new(8, "En Zn + Cu²⁺ → Zn²⁺ + Cu, ¿qué especie se oxida?", "Zn", ["Cu", "Cu²⁺", "Zn²⁺"], "El zinc pierde dos electrones, y perder electrones es oxidarse."),
        new(8, "¿Qué forma tiene la molécula de metano, CH₄?", "Tetraédrica", ["Cuadrada plana", "Lineal", "Piramidal"], "Los cuatro enlaces se alejan lo más posible, a unos 109,5°."),
        new(8, "Una sustancia radiactiva reduce su cantidad a la mitad cada 8 días. ¿Qué fracción queda a los 24 días?", "1/8", ["1/3", "1/4", "1/16"], "Pasan tres períodos: 1/2 × 1/2 × 1/2 = 1/8."),

        new(9, "En N₂ + 3 H₂ ⇌ 2 NH₃ (todos gases), ¿hacia dónde se desplaza el equilibrio si se comprime la mezcla?", "Hacia el NH₃, porque hay menos moles de gas", ["Hacia el N₂ y el H₂, porque hay más moles de gas", "No se desplaza, porque la presión no influye", "Hacia el N₂ y el H₂, porque pesan menos"], "Según Le Châtelier, el sistema compensa pasando de 4 moles de gas a 2."),
        new(9, "¿Qué volumen ocupan 2 moles de un gas ideal a 0 °C y 1 atm?", "44,8 L", ["11,2 L", "22,4 L", "2 L"], "Un mol ocupa 22,4 L en esas condiciones."),
        new(9, "¿Cuántos isómeros estructurales tiene el C₄H₁₀?", "2", ["1", "3", "4"], "Son el butano y el metilpropano (isobutano)."),
        new(9, "¿Qué mezcla forma una solución reguladora (que resiste cambios de pH)?", "Ácido acético y acetato de sodio", ["Ácido clorhídrico y cloruro de sodio", "Hidróxido de sodio y cloruro de sodio", "Agua y azúcar"], "Se necesita un ácido débil junto con su base conjugada."),
        new(9, "Reaccionan 4 g de H₂ con 16 g de O₂ para formar agua. ¿Cuál es el reactivo limitante? (H = 1, O = 16)", "El oxígeno", ["El hidrógeno", "El agua", "Ninguno: se consumen los dos"], "Hay 2 moles de H₂, que necesitarían 1 mol de O₂, y solo hay 0,5."),
        new(9, "La velocidad de una reacción es v = k[A]²[B]. Si [A] se duplica y [B] no cambia, ¿qué pasa con v?", "Se multiplica por 4", ["Se duplica", "Se multiplica por 8", "No cambia"], "[A] está al cuadrado: 2² = 4."),

        new(10, "Si en una reacción ΔH es negativo y ΔS es positivo, ¿cuándo es espontánea?", "A cualquier temperatura", ["Solo a temperaturas altas", "Solo a temperaturas bajas", "Nunca"], "ΔG = ΔH − TΔS siempre resulta negativo."),
        new(10, "¿Qué hibridación tienen los carbonos del eteno, C₂H₄?", "sp²", ["sp", "sp³", "sp³d"], "Cada carbono forma tres enlaces sigma y uno pi."),
        new(10, "El producto de solubilidad de una sal AB es 1 × 10⁻¹⁰. ¿Cuál es su solubilidad en agua pura?", "1 × 10⁻⁵ mol/L", ["1 × 10⁻¹⁰ mol/L", "5 × 10⁻¹¹ mol/L", "1 × 10⁻²⁰ mol/L"], "Se disuelven iguales cantidades de A y B: s² = 10⁻¹⁰, entonces s = 10⁻⁵."),
        new(10, "¿Cuál de estas sales forma una solución básica en agua?", "Acetato de sodio", ["Cloruro de amonio", "Cloruro de sodio", "Nitrato de potasio"], "El acetato es la base conjugada de un ácido débil y libera iones OH⁻."),
        new(10, "¿Qué número cuántico describe la forma de un orbital?", "El secundario (l)", ["El principal (n)", "El magnético (m)", "El de espín (s)"], "El valor de l distingue los orbitales s, p, d y f."),

        new(3, "¿Qué gas del aire necesita una vela para seguir encendida?", "Oxígeno", ["Dióxido de carbono", "Helio", "Nitrógeno"], "Sin oxígeno no hay combustión y la llama se apaga."),
        new(3, "¿En qué estado está el agua a 120 °C y presión normal?", "Gaseoso", ["Líquido", "Plasma", "Sólido"], "A presión normal hierve a 100 °C."),
        new(4, "¿Qué metal es líquido a temperatura ambiente?", "Mercurio", ["Aluminio", "Plomo", "Zinc"], "El mercurio se vuelve sólido cerca de los −39 °C."),
        new(4, "¿Cuál es la fórmula del ozono?", "O₃", ["CO₂", "O₂", "H₂O₂"], "El ozono tiene tres átomos de oxígeno."),
        new(5, "¿Qué gas se libera cuando el zinc reacciona con ácido clorhídrico?", "Hidrógeno", ["Cloro", "Dióxido de carbono", "Oxígeno"], "Zn + 2 HCl → ZnCl₂ + H₂."),
        new(5, "¿Cómo se llama una columna de la tabla periódica?", "Grupo", ["Capa", "Período", "Serie"], "Las filas se llaman períodos. Los elementos de un grupo se comportan de forma parecida."),
        new(6, "¿Qué aleación se hace principalmente con cobre y estaño?", "Bronce", ["Acero", "Latón", "Peltre"], "El latón es cobre con zinc."),
        new(6, "¿Por qué el grafito conduce la electricidad y el diamante no?", "Tiene electrones que se mueven con libertad", ["Contiene átomos de metal", "Está formado por iones", "Sus átomos son más pesados"], "En el grafito cada carbono usa tres enlaces y le queda un electrón móvil."),
        new(7, "¿Cómo se reconoce en el laboratorio el hidrógeno?", "Estalla levemente al acercarle una llama", ["Enturbia el agua de cal", "Reaviva una astilla con brasa", "Blanquea el papel tornasol húmedo"], "El agua de cal identifica el CO₂; la astilla, el oxígeno, y el papel que se blanquea, el cloro."),
        new(7, "¿Cuál es el componente principal del gas natural?", "Metano", ["Butano", "Etileno", "Propano"], "El metano, CH₄, es el hidrocarburo más sencillo."),
        new(7, "¿Qué gas de la quema de carbón con azufre causa lluvia ácida?", "Dióxido de azufre", ["Metano", "Monóxido de carbono", "Ozono"], "El SO₂ termina formando ácido sulfúrico en las nubes."),
        new(8, "¿Cuántos gramos de CO₂ se forman al quemar por completo 12 g de carbono? (C = 12, O = 16)", "44 g", ["12 g", "28 g", "32 g"], "12 g son un mol de carbono, que da un mol de CO₂: 12 + 32 = 44 g."),
        new(9, "¿Qué ley dice que el calor total de una reacción no depende de los pasos intermedios?", "Ley de Hess", ["Ley de Dalton", "Ley de Henry", "Ley de Raoult"], "Por eso se pueden sumar las entalpías de varias reacciones."),
        new(9, "En la electrólisis del cloruro de sodio fundido, ¿qué se obtiene en el cátodo?", "Sodio", ["Cloro", "Hidrógeno", "Oxígeno"], "En el cátodo los iones Na⁺ ganan electrones; el cloro sale en el ánodo."),
        new(9, "¿Cuál es el pH a 25 °C de una solución con [OH⁻] = 10⁻³ M?", "11", ["3", "7", "10"], "pOH = 3, y pH = 14 − 3 = 11."),
        new(10, "En una pila, el cátodo tiene E° = +0,34 V y el ánodo E° = −0,76 V. ¿Qué voltaje da?", "1,10 V", ["−1,10 V", "0,42 V", "−0,42 V"], "E° = cátodo − ánodo = 0,34 − (−0,76) = 1,10 V."),
        new(10, "¿Cómo se llaman dos moléculas que son imagen en el espejo y no se pueden superponer?", "Enantiómeros", ["Isótopos", "Isómeros de cadena", "Alótropos"], "Son como la mano izquierda y la derecha.")
    ];

    private static readonly Entry[] General =
    [
        new(3, "¿Qué idea expresa el refrán «Más vale prevenir que curar»?", "Es mejor evitar un problema que arreglarlo después", ["Los médicos son innecesarios", "Todo problema tiene solución", "Hay que actuar sin pensar"], "Prevenir significa actuar antes de que aparezca el problema."),
        new(3, "¿En qué órgano pasa el oxígeno del aire a la sangre?", "En los pulmones", ["En el corazón", "En el estómago", "En el hígado"], "El intercambio de gases ocurre en los alvéolos de los pulmones."),
        new(3, "¿Quién dirigió la expedición española que llegó a América en 1492?", "Cristóbal Colón", ["Francisco Pizarro", "Hernán Cortés", "Fernando de Magallanes"], "Colón llegó el 12 de octubre de 1492."),
        new(3, "¿Qué papel cumplen las plantas en una cadena alimentaria?", "Productores", ["Consumidores primarios", "Consumidores secundarios", "Descomponedores"], "Producen su propio alimento con la luz del Sol."),
        new(3, "¿Qué expresión completa mejor la frase «Estudió mucho; ___, aprobó el examen»?", "por lo tanto", ["en cambio", "sin embargo", "aunque"], "La segunda parte es consecuencia de la primera."),

        new(4, "¿Qué civilización construyó Machu Picchu?", "La inca", ["La azteca", "La maya", "La muisca"], "Los incas la construyeron en el siglo XV, en el actual Perú."),
        new(4, "Ningún reptil tiene pelo. La iguana es un reptil. ¿Qué se concluye?", "La iguana no tiene pelo", ["Todo animal sin pelo es un reptil", "Algunas iguanas tienen pelo", "La iguana no es un animal"], "Lo que vale para todos los reptiles vale para la iguana."),
        new(4, "¿Qué se conmemora en México el 16 de septiembre?", "El inicio de la Independencia", ["El inicio de la Revolución", "La batalla de Puebla", "La Constitución de 1917"], "Recuerda el Grito de Dolores de 1810; la batalla de Puebla es el 5 de mayo."),
        new(4, "En una célula animal, ¿dónde está la mayor parte del ADN?", "En el núcleo", ["En la membrana", "En los ribosomas", "En el citoplasma"], "El núcleo guarda casi todo el material genético."),
        new(4, "En Colombia, ¿qué mecanismo protege con rapidez los derechos fundamentales?", "La acción de tutela", ["El cabildo abierto", "El referendo", "El voto en blanco"], "La creó la Constitución de 1991 y se resuelve en 10 días."),

        new(5, "«Salió tarde de casa, así que perdió el tren». ¿Qué relación hay entre las dos ideas?", "Causa y consecuencia", ["Comparación", "Oposición", "Ejemplo"], "«Así que» introduce la consecuencia de salir tarde."),
        new(5, "¿Qué ley dice que un objeto sigue moviéndose igual si ninguna fuerza neta actúa sobre él?", "La primera ley de Newton", ["La segunda ley de Newton", "La tercera ley de Newton", "La ley de Ohm"], "También se llama ley de la inercia."),
        new(5, "¿Quién escribió «Cien años de soledad»?", "Gabriel García Márquez", ["Jorge Luis Borges", "Julio Cortázar", "Mario Vargas Llosa"], "El escritor colombiano la publicó en 1967."),
        new(5, "¿Qué documento aprobó la ONU en 1948?", "La Declaración Universal de los Derechos Humanos", ["La Carta Magna", "El Tratado de Versalles", "El Protocolo de Kioto"], "Se aprobó el 10 de diciembre de 1948 en París."),
        new(5, "Un experimento mide cuánto crecen unas plantas iguales con distintas horas de luz. ¿Qué variable cambia el investigador a propósito?", "Las horas de luz", ["La altura de las plantas", "El tipo de planta", "La cantidad de agua"], "Es la variable independiente; la altura es lo que se mide."),

        new(6, "¿Qué proceso produce dos células con los mismos cromosomas que la original?", "La mitosis", ["La fecundación", "La meiosis", "La ósmosis"], "La meiosis, en cambio, reduce los cromosomas a la mitad."),
        new(6, "¿Quién dirigió el cruce de los Andes de 1817 para liberar a Chile?", "José de San Martín", ["Antonio José de Sucre", "Manuel Belgrano", "Simón Bolívar"], "San Martín partió de Mendoza con el Ejército de los Andes."),
        new(6, "«Todo el mundo usa esta marca, así que es la mejor». ¿Qué error tiene este argumento?", "Confunde popularidad con calidad", ["Ataca a una persona", "Ofrece solo dos opciones", "Repite la pregunta"], "Que muchas personas usen algo no demuestra que sea lo mejor."),
        new(6, "Si los precios suben un 10 % y tu salario no cambia, ¿qué pasa con tu poder de compra?", "Disminuye", ["Aumenta", "Se duplica", "Queda igual"], "Con el mismo dinero compras menos cosas."),
        new(6, "¿Qué recurso literario hay en «Sus ojos eran dos luceros»?", "Metáfora", ["Onomatopeya", "Símil", "Anáfora"], "Identifica los ojos con luceros sin usar «como»; con «como» sería un símil."),
        new(6, "¿Qué hace un narrador omnisciente?", "Conoce lo que piensan y sienten todos los personajes", ["Cuenta solo su propia historia", "Solo describe lo que se ve desde fuera", "Habla directamente con un único personaje"], "Omnisciente significa «que todo lo sabe»."),

        new(7, "Dos padres tienen genes Aa. ¿Qué probabilidad hay de que un hijo sea aa?", "1/4", ["0", "1/2", "3/4"], "Las combinaciones son AA, Aa, Aa y aa: una de cuatro."),
        new(7, "¿Qué proceso comenzó en 1910 contra el gobierno de Porfirio Díaz?", "La Revolución mexicana", ["La Guerra de Reforma", "La Guerra Cristera", "La Independencia de México"], "Francisco I. Madero llamó a levantarse el 20 de noviembre de 1910."),
        new(7, "Se deja caer un objeto sin resistencia del aire. ¿Qué velocidad tiene a los 3 segundos? (g = 10 m/s²)", "30 m/s", ["10 m/s", "45 m/s", "90 m/s"], "v = g × t = 10 × 3 = 30 m/s; 45 metros es la distancia que recorre."),
        new(7, "¿Qué pensador defendió separar los poderes en «El espíritu de las leyes»?", "Montesquieu", ["Hobbes", "Rousseau", "Voltaire"], "Montesquieu publicó la obra en 1748."),
        new(7, "Una resistencia de 4 Ω se conecta a 12 V. ¿Qué corriente circula?", "3 A", ["0,33 A", "8 A", "48 A"], "Ley de Ohm: I = V ÷ R = 12 ÷ 4 = 3 A."),

        new(8, "«Si llueve, la calle se moja». La calle no está mojada. ¿Qué se concluye?", "No llovió", ["Llovió poco", "Va a llover", "No se puede concluir nada"], "Si hubiera llovido, la calle estaría mojada."),
        new(8, "¿Qué virreinato, creado en 1776, tuvo su capital en Buenos Aires?", "El del Río de la Plata", ["El de Nueva España", "El de Nueva Granada", "El del Perú"], "Se separó del Virreinato del Perú."),
        new(8, "En verano suben las ventas de helado y también los ahogamientos. ¿Cuál es la mejor explicación?", "El calor aumenta las dos cosas", ["El helado causa ahogamientos", "Los ahogamientos hacen vender helado", "Uno de los dos datos es falso"], "Que dos cosas ocurran juntas no significa que una cause la otra."),
        new(8, "¿Qué molécula lleva la información del ADN hasta los ribosomas?", "El ARN mensajero", ["El ARN de transferencia", "El ATP", "La hemoglobina"], "El ribosoma lee el ARN mensajero para fabricar proteínas."),
        new(8, "En economía, ¿qué es el costo de oportunidad?", "El valor de la mejor alternativa a la que se renuncia", ["El precio de un producto en oferta", "La ganancia de una inversión", "El dinero que se pierde por la inflación"], "Elegir una opción implica dejar de lado lo que habría dado la otra."),
        new(8, "Un cuerpo duplica su velocidad. ¿Qué pasa con su energía cinética?", "Se multiplica por 4", ["Se duplica", "Se multiplica por 8", "No cambia"], "La energía cinética depende del cuadrado de la velocidad."),
        new(8, "¿Qué corriente filosófica sostiene que el conocimiento viene sobre todo de la experiencia?", "El empirismo", ["El idealismo", "El racionalismo", "El estoicismo"], "Locke y Hume son dos de sus representantes."),

        new(9, "¿Qué batalla de 1824 aseguró la independencia del Perú?", "Ayacucho", ["Boyacá", "Carabobo", "Maipú"], "Sucre venció al ejército realista el 9 de diciembre de 1824."),
        new(9, "Una enfermedad recesiva está en el cromosoma X. La madre es portadora y el padre está sano. ¿Qué probabilidad tiene cada hijo varón de padecerla?", "50 %", ["0 %", "25 %", "100 %"], "El varón recibe uno de los dos cromosomas X de su madre."),
        new(9, "¿Con qué apodo se conoce la Constitución española de 1812?", "La Pepa", ["La Gloriosa", "La Niña Bonita", "La Carta Magna"], "Se aprobó en Cádiz el 19 de marzo, día de San José (Pepe)."),
        new(9, "«No le creas su estudio sobre nutrición: él come muy mal». ¿Qué falacia es?", "Ad hominem", ["Falsa causa", "Hombre de paja", "Petición de principio"], "Ataca a la persona en lugar de discutir sus pruebas."),
        new(9, "¿Qué modelo económico buscó que América Latina fabricara lo que antes importaba?", "La industrialización por sustitución de importaciones", ["El librecambio", "El mercantilismo", "La fisiocracia"], "Se extendió a mediados del siglo XX, con apoyo de la CEPAL."),

        new(10, "Según Kant, ¿cómo pide actuar el imperativo categórico?", "Según una norma que pueda valer para todos", ["Buscando la mayor felicidad para la mayoría", "Buscando el punto medio entre dos extremos", "Según lo que ordene la costumbre"], "La mayor felicidad es la idea del utilitarismo; el punto medio, la de Aristóteles."),
        new(10, "Según Karl Popper, ¿qué distingue a una teoría científica?", "Que se podría demostrar que es falsa", ["Que está demostrada para siempre", "Que la acepta la mayoría", "Que explica cualquier resultado posible"], "Popper llamó a esta idea falsabilidad."),
        new(10, "En una población en equilibrio genético, la frecuencia del alelo recesivo es 0,2. ¿Qué proporción es Aa?", "0,32", ["0,04", "0,16", "0,64"], "Hardy-Weinberg: 2pq = 2 × 0,8 × 0,2 = 0,32."),
        new(10, "Ningún A es B. Algunos C son B. ¿Qué se concluye con seguridad?", "Algunos C no son A", ["Algunos C son A", "Ningún C es A", "Todos los C son B"], "Los C que son B no pueden ser A; de los demás C no sabemos nada."),
        new(10, "Un satélite gira en órbita circular. ¿Cuánto trabajo hace la gravedad sobre él?", "Cero, porque es perpendicular al movimiento", ["Positivo, porque lo atrae", "Negativo, porque lo frena", "Depende de la masa del satélite"], "Una fuerza perpendicular al desplazamiento cambia la dirección, no la energía."),

        // History, science, arts, sport and everyday economics from many countries.
        new(3, "En un partido de fútbol, ¿cuántos jugadores empiezan por cada equipo?", "11", ["9", "10", "12"], "Son 10 jugadores de campo y un portero."),
        new(3, "¿Quién pintó la «Mona Lisa»?", "Leonardo da Vinci", ["Miguel Ángel", "Pablo Picasso", "Vincent van Gogh"], "El cuadro está en el museo del Louvre, en París."),
        new(3, "¿Cada cuántos años se celebran los Juegos Olímpicos de verano?", "4", ["2", "3", "5"], "Los de invierno también son cada 4 años, en años distintos."),
        new(3, "¿Qué planeta se conoce como el planeta rojo?", "Marte", ["Júpiter", "Mercurio", "Venus"], "Su color viene del óxido de hierro de su superficie."),
        new(3, "¿Qué instrumento tiene teclas blancas y negras?", "El piano", ["El violín", "La flauta", "La trompeta"], "Un piano común tiene 88 teclas."),
        new(3, "¿En qué ciudad está el museo del Louvre?", "París", ["Londres", "Madrid", "Roma"], "Es uno de los museos más visitados del mundo."),
        new(4, "¿Qué significa en español la palabra inglesa «library»?", "Biblioteca", ["Librería", "Libreta", "Libro"], "Se parecen, pero librería se dice «bookstore»."),
        new(4, "¿Qué baile nació a orillas del Río de la Plata?", "El tango", ["El flamenco", "La salsa", "La samba"], "Surgió en Buenos Aires y Montevideo a finales del siglo XIX."),
        new(4, "¿Quién fue la primera persona en pisar la Luna?", "Neil Armstrong", ["Buzz Aldrin", "Michael Collins", "Yuri Gagarin"], "Fue el 20 de julio de 1969; Gagarin fue el primero en viajar al espacio."),
        new(4, "¿Quién escribió «Romeo y Julieta»?", "William Shakespeare", ["Dante Alighieri", "Miguel de Cervantes", "Molière"], "La escribió a finales del siglo XVI."),
        new(4, "¿Qué muro cayó en 1989?", "El muro de Berlín", ["El muro de Adriano", "La Gran Muralla china", "El muro de los Lamentos"], "Separaba Berlín Oriental de Berlín Occidental."),
        new(4, "¿Quién pintó «La noche estrellada»?", "Vincent van Gogh", ["Claude Monet", "Edvard Munch", "Salvador Dalí"], "La pintó en 1889, en Saint-Rémy, Francia."),
        new(5, "¿Quién pintó el «Guernica»?", "Pablo Picasso", ["Francisco de Goya", "Joan Miró", "Salvador Dalí"], "Lo pintó en 1937 tras el bombardeo de esa ciudad vasca."),
        new(5, "¿Cuántos huesos tiene normalmente una persona adulta?", "206", ["106", "306", "406"], "Un bebé tiene más, porque algunos se unen al crecer."),
        new(5, "¿Qué país ganó el primer Mundial de fútbol, en 1930?", "Uruguay", ["Argentina", "Brasil", "Italia"], "Uruguay venció 4-2 a Argentina en Montevideo."),
        new(5, "¿Qué revolución suele asociarse con la toma de la Bastilla, en 1789?", "La francesa", ["La estadounidense", "La industrial", "La rusa"], "La Bastilla era una prisión de París."),
        new(5, "¿Quién lideró la resistencia no violenta de India contra el dominio británico?", "Mahatma Gandhi", ["Indira Gandhi", "Nelson Mandela", "Rabindranath Tagore"], "India se independizó en 1947."),
        new(5, "¿Qué vitamina produce la piel cuando recibe luz solar?", "Vitamina D", ["Vitamina A", "Vitamina C", "Vitamina K"], "La vitamina D ayuda a absorber el calcio."),
        new(5, "¿Qué arquitecto diseñó la mayor parte de la Sagrada Familia de Barcelona?", "Antoni Gaudí", ["Le Corbusier", "Oscar Niemeyer", "Santiago Calatrava"], "Gaudí trabajó en ella hasta su muerte, en 1926."),
        new(6, "¿Quién compuso la Novena Sinfonía, que incluye el «Himno a la alegría»?", "Ludwig van Beethoven", ["Antonio Vivaldi", "Johann Sebastian Bach", "Wolfgang Amadeus Mozart"], "Cuando la estrenó, en 1824, ya estaba casi totalmente sordo."),
        new(6, "¿Qué gran torneo de tenis se juega sobre césped?", "Wimbledon", ["Abierto de Australia", "Abierto de Estados Unidos", "Roland Garros"], "Roland Garros se juega en arcilla y los otros dos en pista dura."),
        new(6, "¿Quién descubrió la penicilina en 1928?", "Alexander Fleming", ["Jonas Salk", "Louis Pasteur", "Robert Koch"], "Notó que un hongo mataba las bacterias de su cultivo."),
        new(6, "¿Qué pueblo desarrolló la escritura cuneiforme?", "Los sumerios", ["Los egipcios", "Los fenicios", "Los griegos"], "Apareció en Mesopotamia hacia el 3200 antes de Cristo."),
        new(6, "¿Qué idioma tiene más hablantes nativos?", "El chino mandarín", ["El español", "El hindi", "El inglés"], "El inglés gana si se suman quienes lo aprendieron como segunda lengua."),
        new(6, "¿Qué distancia tiene un maratón?", "42,195 km", ["21,097 km", "40 km", "50 km"], "21,097 km es la media maratón."),
        new(6, "¿Qué órgano produce la insulina?", "El páncreas", ["El bazo", "El hígado", "El riñón"], "La insulina ayuda a que el azúcar de la sangre entre en las células."),
        new(6, "¿Quién pintó el techo de la Capilla Sixtina?", "Miguel Ángel", ["Botticelli", "Leonardo da Vinci", "Rafael"], "Lo pintó entre 1508 y 1512."),
        new(7, "¿Quién dirigió la película «El laberinto del fauno»?", "Guillermo del Toro", ["Alejandro González Iñárritu", "Alfonso Cuarón", "Pedro Almodóvar"], "El director mexicano la estrenó en 2006."),
        new(7, "¿A qué movimiento artístico pertenece Claude Monet?", "Impresionismo", ["Barroco", "Cubismo", "Surrealismo"], "El nombre viene de su cuadro «Impresión, sol naciente»."),
        new(7, "¿Qué hecho de 1914 desencadenó la Primera Guerra Mundial?", "El asesinato del archiduque Francisco Fernando", ["La invasión de Polonia", "La Revolución rusa", "El hundimiento del Lusitania"], "Ocurrió en Sarajevo; la invasión de Polonia inició la Segunda Guerra Mundial."),
        new(7, "¿Quién compuso «Las cuatro estaciones»?", "Antonio Vivaldi", ["Frédéric Chopin", "Georg Friedrich Händel", "Johann Sebastian Bach"], "Son cuatro conciertos para violín publicados en 1725."),
        new(7, "¿Qué presidente de Chile fue derrocado en 1973?", "Salvador Allende", ["Eduardo Frei Montalva", "Jorge Alessandri", "Patricio Aylwin"], "El golpe de Estado del 11 de septiembre inició la dictadura de Pinochet."),
        new(7, "¿Qué mide el producto interno bruto de un país?", "El valor de los bienes y servicios finales que produce", ["El dinero que guarda su banco central", "El total de sus deudas", "La diferencia entre ricos y pobres"], "Se mide en un período, casi siempre un año o un trimestre."),
        new(7, "¿Qué batalla de 1815 fue la derrota definitiva de Napoleón?", "Waterloo", ["Austerlitz", "Leipzig", "Trafalgar"], "Después fue desterrado a la isla de Santa Elena."),
        new(8, "¿Cuál fue el último país de América en abolir la esclavitud, en 1888?", "Brasil", ["Cuba", "Estados Unidos", "Haití"], "Lo hizo con la llamada Ley Áurea."),
        new(8, "¿Quién fue la primera persona de América Latina en ganar el Nobel de Literatura?", "Gabriela Mistral", ["Miguel Ángel Asturias", "Octavio Paz", "Pablo Neruda"], "La poeta chilena lo ganó en 1945."),
        new(8, "¿Qué plan de Estados Unidos ayudó a reconstruir Europa occidental tras 1945?", "El Plan Marshall", ["El Plan Colombo", "El Plan Dawes", "El Plan Schuman"], "Comenzó en 1948; el Plan Dawes es de 1924."),
        new(8, "¿Qué gimnasta logró el primer 10 perfecto en unos Juegos Olímpicos, en 1976?", "Nadia Comăneci", ["Larisa Latýnina", "Olga Korbut", "Simone Biles"], "La rumana tenía 14 años, y el marcador mostró 1,00 porque no podía mostrar 10."),
        new(8, "¿Qué país fue el primero en reconocer el voto femenino a nivel nacional, en 1893?", "Nueva Zelanda", ["Estados Unidos", "Finlandia", "Reino Unido"], "Finlandia lo hizo en 1906 y Estados Unidos en 1920."),
        new(8, "¿Quién escribió «El segundo sexo»?", "Simone de Beauvoir", ["Hannah Arendt", "Rosa Luxemburgo", "Virginia Woolf"], "Publicado en 1949, es una obra clave del feminismo."),
        new(8, "¿Qué figura literaria hay en «un silencio ensordecedor»?", "Oxímoron", ["Aliteración", "Anáfora", "Metonimia"], "Une dos ideas opuestas en una misma expresión."),
        new(8, "¿Quién pintó «El jardín de las delicias»?", "El Bosco", ["Alberto Durero", "El Greco", "Jan van Eyck"], "El cuadro está en el museo del Prado, en Madrid."),
        new(9, "¿Qué proceso modernizó Japón a partir de 1868?", "La Restauración Meiji", ["La Rebelión Taiping", "El período Heian", "El shogunato Tokugawa"], "Devolvió el poder al emperador y terminó con el shogunato Tokugawa."),
        new(9, "¿Quién dirigió la película «Los siete samuráis»?", "Akira Kurosawa", ["Hayao Miyazaki", "Kenji Mizoguchi", "Yasujirō Ozu"], "Se estrenó en 1954 e inspiró «Los siete magníficos»."),
        new(9, "¿Qué compositor escribió las «Bachianas brasileiras»?", "Heitor Villa-Lobos", ["Alberto Ginastera", "Antônio Carlos Jobim", "Astor Piazzolla"], "Mezclan música popular de Brasil con el estilo de Bach."),
        new(9, "¿En qué conferencia de 1884 y 1885 las potencias europeas fijaron reglas para repartirse África?", "La de Berlín", ["La de Versalles", "La de Viena", "La de Yalta"], "No participó ningún gobernante africano."),
        new(9, "¿Cómo se llamó la política de transparencia y apertura informativa de Gorbachov?", "Glásnost", ["Perestroika", "Politburó", "Sovjós"], "La perestroika fue la reestructuración económica."),
        new(9, "¿Qué principio dice que no se pueden conocer a la vez, con total precisión, la posición y el momento de una partícula?", "El de incertidumbre de Heisenberg", ["El de Arquímedes", "El de Bernoulli", "El de exclusión de Pauli"], "Heisenberg lo formuló en 1927."),
        new(10, "¿Qué acuerdos de 1648 pusieron fin a la Guerra de los Treinta Años?", "La Paz de Westfalia", ["La Paz de Augsburgo", "La Paz de Cateau-Cambrésis", "La Paz de Utrecht"], "Suelen considerarse el origen del sistema moderno de Estados."),
        new(10, "¿Quién compuso «La consagración de la primavera»?", "Ígor Stravinski", ["Claude Debussy", "Dmitri Shostakóvich", "Piotr Chaikovski"], "Su estreno en París, en 1913, terminó en escándalo."),
        new(10, "¿Qué historiador griego narró la guerra del Peloponeso, en la que él mismo combatió?", "Tucídides", ["Heródoto", "Plutarco", "Polibio"], "Heródoto narró las guerras contra los persas."),
        new(10, "¿Qué enzima fija el dióxido de carbono en la fotosíntesis?", "RuBisCO", ["Amilasa", "ATP sintasa", "Catalasa"], "Actúa en el ciclo de Calvin y es una de las proteínas más abundantes de la Tierra."),
        new(10, "¿Qué demostró Alan Turing sobre el «problema de la parada»?", "Que ningún programa puede decidir siempre si otro terminará", ["Que todo programa termina tarde o temprano", "Que las máquinas pueden pensar", "Que todo código secreto se puede romper"], "Lo demostró en 1936: hay problemas que ningún algoritmo puede resolver."),
        new(10, "Si la demanda de un producto es inelástica y su precio sube, ¿qué pasa con el ingreso total de los vendedores?", "Aumenta", ["Disminuye", "No cambia", "Baja a cero"], "La cantidad vendida cae en menor proporción de lo que sube el precio.")
    ];
}

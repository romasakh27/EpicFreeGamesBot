# Epic Games API — что известно из кода

Текущая реализация: `src/EpicFreeGamesBot.Infrastructure/Epic/EpicPromotionsParser.cs` (разбор) и `EpicGamesClient.cs` (HTTP).
Реальный ответ для тестов: `tests/EpicFreeGamesBot.UnitTests/Epic/Fixtures/free-games-2026-12-02.json`.
Код прототипа, где разбор появился впервые: `git show b6246b6:EpicFreeGamesBot.API/Controllers/TelegramController.cs`.

## Правила разбора (этап 1)

1. **Раздача** — элемент с **активной** акцией (`promotions.promotionalOffers[].promotionalOffers[]`) с `discountPercentage == 0`. Берётся первая такая акция.
2. **Проверка по цене:** если указана цена `price.totalPrice.discountPrice`, она должна быть 0.
3. **Не раздачи:** будущие акции (`upcomingPromotionalOffers`) и скидки меньше 100%.
4. **Опознание игры:** пара `namespace` + `id` элемента.
5. **Slug:** `offerMappings[].pageSlug`, затем `catalogNs.mappings[].pageSlug`, затем `productSlug` без `/home`.
6. **Постер:** `OfferImageTall`, затем `Thumbnail`, `DieselStoreFrontTall`, `OfferImageWide`, `DieselStoreFrontWide`, затем любой.
7. **Ссылка в сообщении:** `https://store.epicgames.com/<locale>/p/<slug>`.
8. **Пропуски и ошибки:** элемент без title, namespace или id пропускается. Если в ответе нет `data.Catalog.searchStore.elements`, бросается `JsonException`, и проверка считается неуспешной.

В ответе от 2026-12-02 было 14 элементов, раздачами из них были 2: Bread and Fred (+ будущая скидка 40%) и Firestone (F2P с акцией 0%).
Официальной документации у этого эндпоинта нет; структура ниже — то, на что опирается код.

## Эндпоинт

```
GET https://store-site-backend-static-ipv4.ak.epicgames.com/freeGamesPromotions?locale=ru&country=UZ&allowCountries=UZ
```

Без авторизации. HttpClient `"EpicGamesApi"`, timeout 10 с. `locale`/`country` захардкожены.

## Используемые поля JSON

```
data.Catalog.searchStore.elements[]          — список игр (раздачи текущие и будущие + прочее)
  .title                                     — название
  .keyImages[] { type, url }                 — картинки; берётся type == "OfferImageTall"
  .offerMappings[0].pageSlug                 — слаг страницы магазина (основной источник)
  .catalogNs.mappings[0].pageSlug            — запасной источник слага
  .price.totalPrice.discountPrice            — текущая цена со скидкой; 0 ⇒ сейчас бесплатно
  .promotions.promotionalOffers[].promotionalOffers[]          — активные акции
  .promotions.upcomingPromotionalOffers[].promotionalOffers[]  — будущие акции
      { startDate, endDate, discountSetting.discountPercentage }
      discountPercentage == 0 трактуется как «бесплатно»
```

## Наблюдения из истории

- Первая версия (коммит `da2f80c`) брала `offerMappings[0]` и `promotionalOffers[0]` напрямую и падала/не работала
  на части игр — эти поля были закомментированы. В `0db3cf1` переписано на защитный разбор с `TryGetProperty`
  и запасным `catalogNs.mappings`. Отсюда вывод: у части элементов `offerMappings` пуст, а `promotions` бывает `null`.
- Фильтр `discountPrice == 0` берёт только то, что бесплатно **сейчас**; будущие раздачи («Скоро бесплатно») сюда не попадают,
  хотя разбор дат умеет смотреть `upcomingPromotionalOffers`.

## Не проверено

- Формат ссылки на страницу игры из `pageSlug` — в коде ссылка не строится, бот выводит слаг как текст.
- Поведение для «mystery games» и бандлов (у них бывают заглушки вместо названия/картинок).

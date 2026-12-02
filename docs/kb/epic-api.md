# Epic Games API — что известно из кода

Источник: прототип, удалённый на этапе 0. Посмотреть его можно так:
`git show b6246b6:EpicFreeGamesBot.API/Controllers/TelegramController.cs` и
`git show b6246b6:EpicFreeGamesBot.API/Extentions/ServiceExtensions.cs`.
Разбор переносится в `Infrastructure/Epic` на этапе 1 (DESIGN §5.1, §13).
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

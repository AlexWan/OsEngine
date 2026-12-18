/*
 * Your rights to use code governed by this license http://o-s-a.net/doc/license_simple_engine.pdf
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/


namespace OsEngine.Language
{
    public class MarketLocal
    {

        public string ServerParamPassword => OsLocalization.ConvertToLocString(
           "Eng:Password_" +
           "Ru:Password_");

        public string Message1 => OsLocalization.ConvertToLocString(
            "Eng:No connection to the exchange was found!_" +
            "Ru:Ни одного соединения с биржей не найдено!_");

        public string Message2 => OsLocalization.ConvertToLocString(
            "Eng:Intercepted attempt to place an order when the connection is off!_" +
            "Ru:Перехвачена попытка выставить ордер при выключенном соединении!_");

        public string Message3 => OsLocalization.ConvertToLocString(
            "Eng:Create server _" +
            "Ru:Создан сервер _");

        public string Message4 => OsLocalization.ConvertToLocString(
            "Eng:Revoke all active orders_" +
            "Ru:Отозвать все активные ордера_");

        public string Message5 => OsLocalization.ConvertToLocString(
            "Eng:Revoke current order_" +
            "Ru:Отозвать текущий ордер_");

        public string DeleteCurrentOrder => OsLocalization.ConvertToLocString(
            "Eng:Delete current order_" +
            "Ru:Удалить текущий ордер_");

        public string DeleteOrderInPosition => OsLocalization.ConvertToLocString(
            "Eng:Order belongs to robot_" +
            "Ru:Ордер принадлежит роботу_");

        public string DeleteOrderWillSetState => OsLocalization.ConvertToLocString(
            "Eng:Position will be set to state_" +
            "Ru:Позиция будет переведена в статус_");

        public string DeleteOrderConfirm => OsLocalization.ConvertToLocString(
            "Eng:Order will be removed from the position and from the active orders table. Continue?_" +
            "Ru:Ордер будет удалён из позиции и из таблицы активных ордеров. Продолжить?_");

        public string DeleteOrderNotFound => OsLocalization.ConvertToLocString(
            "Eng:Order does not belong to any position. It will be removed only from the active orders table. Continue?_" +
            "Ru:Ордер не принадлежит ни одной позиции. Он будет удалён только из таблицы активных ордеров. Продолжить?_");

        public string TitleConnectorCandle => OsLocalization.ConvertToLocString(
            "Eng:Data flow connection_" +
            "Ru:Подключение потока данных_");

        public string ButtonAccept => OsLocalization.ConvertToLocString(
            "Eng:Accept_" +
            "Ru:Принять_");

        public string Label1 => OsLocalization.ConvertToLocString(
            "Eng:Server_" +
            "Ru:Торговый сервер_");

        public string Label2 => OsLocalization.ConvertToLocString(
            "Eng:Order execution_" +
            "Ru:Исполнение ордеров_");

        public string Label3 => OsLocalization.ConvertToLocString(
            "Eng:Portfolio for operations_" +
            "Ru:Портфель для операций_");

        public string Label4 => OsLocalization.ConvertToLocString(
            "Eng:Execute trades in the emulator_" +
            "Ru:Исполнять сделки в эмуляторе_");

        public string Label5 => OsLocalization.ConvertToLocString(
            "Eng:Candles settings_" +
            "Ru:Настройки свечей_");

        public string Label6 => OsLocalization.ConvertToLocString(
            "Eng:Classes displayed_" +
            "Ru:Класс бумаг_");

        public string Label7 => OsLocalization.ConvertToLocString(
            "Eng:Security_" +
            "Ru:Инструмент_");

        public string Label8 => OsLocalization.ConvertToLocString(
            "Eng:From what we collect candles_" +
            "Ru:Из чего собираем свечи_");

        public string Label9 => OsLocalization.ConvertToLocString(
            "Eng:Candles type_" +
            "Ru:Тип свечей_");

        public string Label10 => OsLocalization.ConvertToLocString(
            "Eng:TimeFrame_" +
            "Ru:ТаймФрейм_");

        public string Label11 => OsLocalization.ConvertToLocString(
            "Eng:Trades count in candle_" +
            "Ru:Трейдов в свече_");

        public string Label12 => OsLocalization.ConvertToLocString(
            "Eng:Build non-trading candles_" +
            "Ru:Строить неторговые свечи_");

        public string Label13 => OsLocalization.ConvertToLocString(
            "Eng:Change delta to close_" +
            "Ru:Изменение дельты для закрытия_");

        public string Label14 => OsLocalization.ConvertToLocString(
            "Eng:Volume to close_" +
            "Ru:Объём для закрытия_");

        public string Label15 => OsLocalization.ConvertToLocString(
            "Eng:Move to close_" +
            "Ru:Движение для закрытия_");

        public string Label16 => OsLocalization.ConvertToLocString(
            "Eng:Build shadows_" +
            "Ru:Строить тени_");

        public string Label17 => OsLocalization.ConvertToLocString(
            "Eng:Size_" +
            "Ru:Размер_");

        public string Label18 => OsLocalization.ConvertToLocString(
            "Eng:Min movement_" +
            "Ru:Минимальное движение_");

        public string Label19 => OsLocalization.ConvertToLocString(
            "Eng:Rollback_" +
            "Ru:Откат_");

        public string Label20 => OsLocalization.ConvertToLocString(
            "Eng:Deploy servers automatically_" +
            "Ru:Авто-развёртывание подключений_");

        public string Label21 => OsLocalization.ConvertToLocString(
           "Eng: Connection state _" +
           "Ru: Статус сервера _");

        public string Label22 => OsLocalization.ConvertToLocString(
         "Eng:Broadcast data_" +
         "Ru:Транслируемые данные_");

        public string Label23 => OsLocalization.ConvertToLocString(
            "Eng:Logging_" +
            "Ru:Лог_");

        public string Label24 => OsLocalization.ConvertToLocString(
            "Eng:Source_" +
            "Ru:Источник_");

        public string Label25 => OsLocalization.ConvertToLocString(
            "Eng:Translation type_" +
            "Ru:Транслируем_");

        public string Label26 => OsLocalization.ConvertToLocString(
            "Eng:From_" +
            "Ru:От_");

        public string Label27 => OsLocalization.ConvertToLocString(
            "Eng:To_" +
            "Ru:До_");

        public string Label28 => OsLocalization.ConvertToLocString(
            "Eng:Sets_" +
            "Ru:Сеты_");

        public string Label29 => OsLocalization.ConvertToLocString(
            "Eng: Broadcast data _" +
            "Ru: Транслируемые данные _");

        public string Label30 => OsLocalization.ConvertToLocString(
            "Eng: Order settings _" +
            "Ru: Настройки исполнения _");

        public string Label31 => OsLocalization.ConvertToLocString(
            "Eng: Portfolio _" +
            "Ru: Общий портфель _");

        public string Label32 => OsLocalization.ConvertToLocString(
            "Eng:Limit slippage_" +
            "Ru:Проскальзывание лимитов_");

        public string Label33 => OsLocalization.ConvertToLocString(
            "Eng:Stop slippage_" +
            "Ru:Проскальзывание стопов_");

        public string Label34 => OsLocalization.ConvertToLocString(
            "Eng:Order execution_" +
            "Ru:Исполнение ордеров_");

        public string Label35 => OsLocalization.ConvertToLocString(
            "Eng:Disabled_" +
            "Ru:Отключено_");

        public string Label36 => OsLocalization.ConvertToLocString(
            "Eng:In steps_" +
            "Ru:В шагах_");

        public string Label37 => OsLocalization.ConvertToLocString(
            "Eng:Price touch_" +
            "Ru:Прикосновение цены_");

        public string Label38 => OsLocalization.ConvertToLocString(
            "Eng:Price crossing_" +
            "Ru:Пересечение цены_");

        public string Label39 => OsLocalization.ConvertToLocString(
            "Eng:Enable portfolio calculation_" +
            "Ru:Включить расчёт портфеля_");

        public string Label40 => OsLocalization.ConvertToLocString(
            "Eng:Initial deposit_" +
            "Ru:Начальный депозит_");

        public string Label41 => OsLocalization.ConvertToLocString(
            "Eng:Server address_" +
            "Ru:Адрес сервера_");

        public string Label42 => OsLocalization.ConvertToLocString(
            "Eng:Base active_" +
            "Ru:Базовый актив_");

        public string Label43 => OsLocalization.ConvertToLocString(
            "Eng:Market_" +
            "Ru:Биржа_");

        public string Label44 => OsLocalization.ConvertToLocString(
            "Eng:Security Type_" +
            "Ru:Тип инструмента_");

        public string Label45 => OsLocalization.ConvertToLocString(
            "Eng:Symbol_" +
            "Ru:Символ_");

        public string Label46 => OsLocalization.ConvertToLocString(
            "Eng:Prime market_" +
            "Ru:Биржа основная_");

        public string Label47 => OsLocalization.ConvertToLocString(
            "Eng:Delete_" +
            "Ru:Удалить_");

        public string Label48 => OsLocalization.ConvertToLocString(
            "Eng:Add_" +
            "Ru:Добавить_");

        public string Label49 => OsLocalization.ConvertToLocString(
            "Eng:The host cannot be empty. Connection terminated_" +
            "Ru:Хост не может быть пустым. Подключение прервано_");

        public string Label50 => OsLocalization.ConvertToLocString(
            "Eng:The port value is not a valid value. Connection terminated_" +
            "Ru:В значении порт не верное значение. Подключение прервано_");

        public string Label51 => OsLocalization.ConvertToLocString(
            "Eng:The value Id number is not a valid value. Connection terminated_" +
            "Ru:В значении номер Id не верное значение. Подключение прервано_");

        public string Label52 => OsLocalization.ConvertToLocString(
            "Eng:There are no securities to download. The connection was stopped. Specify the securities in the appropriate window_" +
            "Ru:Не указаны инструменты которые надо скачать. Подключение остановлено. Укажите инструменты в соответствующем окне_");

        public string Label53 => OsLocalization.ConvertToLocString(
            "Eng:Portfolio created _" +
            "Ru:Создан портфель _");

        public string Label55 => OsLocalization.ConvertToLocString(
            "Eng:Not enough data to start the server_" +
            "Ru:Не хватает данных чтобы запустить сервер_");

        public string Label56 => OsLocalization.ConvertToLocString(
            "Eng:Connection failed. The server is not responding_" +
            "Ru:Подключение не удалось. Сервер не отвечает_");

        public string Label57 => OsLocalization.ConvertToLocString(
            "Eng:Failed to start connection, missing one or more required parameters_" +
            "Ru:Не удалось начать подключение, отсутствует один или несколько обязательных параметров_");

        public string Label58 => OsLocalization.ConvertToLocString(
            "Eng:Login failed_" +
            "Ru:Ошибка входа в систему_");

        public string Label59 => OsLocalization.ConvertToLocString(
            "Eng:Save trades array in Candle_" +
            "Ru:Сохранять трейды в свече_");

        public string Label60 => OsLocalization.ConvertToLocString(
            "Eng:MD is internal?_" +
            "Ru:Стаканы эмулируются?_");

        public string Label61 => OsLocalization.ConvertToLocString(
            "Eng:Currency_" +
            "Ru:Валюта_");

        public string Label62 => OsLocalization.ConvertToLocString(
            "Eng:>>next pos_" +
            "Ru:>>к сделке_");

        public string Label63 => OsLocalization.ConvertToLocString(
            "Eng:>>go to_" +
            "Ru:>>переход к_");

        public string Label64 => OsLocalization.ConvertToLocString(
            "Eng:search..._" +
            "Ru:поиск..._");

        public string Label65 => OsLocalization.ConvertToLocString(
            "Eng:Candle type_" +
            "Ru:Настройки свечей_");

        public string Label66 => OsLocalization.ConvertToLocString(
            "Eng:Securities_" +
            "Ru:Инструменты_");

        public string Label67 => OsLocalization.ConvertToLocString(
            "Eng:Are you sure you want to revoke ALL orders?_" +
            "Ru:Вы уверены что хотите отозвать ВСЕ ордера?_");

        public string Label68 => OsLocalization.ConvertToLocString(
           "Eng:Are you sure you want to call off this order?_" +
           "Ru:Вы точно хотите отозовать этот ордер?_");

        public string Label69 => OsLocalization.ConvertToLocString(
           "Eng:Logo_" +
           "Ru:Логотип_");

        public string Label70 => OsLocalization.ConvertToLocString(
           "Eng:Name_" +
           "Ru:Название_");

        public string Label71 => OsLocalization.ConvertToLocString(
           "Eng:Support_" +
           "Ru:Поддержка_");

        public string Label72 => OsLocalization.ConvertToLocString(
           "Eng:Discount_" +
           "Ru:Скидка_");

        public string Label73 => OsLocalization.ConvertToLocString(
           "Eng:Get discount_" +
           "Ru:Получить скидку_");

        public string Label74 => OsLocalization.ConvertToLocString(
           "Eng:All detected problems are put first \n on the fixing_" +
           "Ru:Все обнаруженные проблемы ставятся в \n первую очередь на правки_");

        public string Label75 => OsLocalization.ConvertToLocString(
          "Eng:All detected problems are put in the \n second turn on the fixing_" +
          "Ru:Все обнаруженные проблемы ставятся во \n вторую очередь на правки_");

        public string Label76 => OsLocalization.ConvertToLocString(
          "Eng:All detected problems must be corrected \n by the users themselves_" +
          "Ru:Все обнаруженные проблемы должны быть \n устранены пользователями самостоятельно_");

        public string Label77 => OsLocalization.ConvertToLocString(
          "Eng:Connectors support rules_" +
          "Ru:Правила поддержки коннекторов_");

        public string Label78 => OsLocalization.ConvertToLocString(
          "Eng:MOEX_" +
          "Ru:Россия_");

        public string Label79 => OsLocalization.ConvertToLocString(
          "Eng:Crypto_" +
          "Ru:Крипта_");

        public string Label80 => OsLocalization.ConvertToLocString(
          "Eng:International_" +
          "Ru:Международные_");

        public string Label81 => OsLocalization.ConvertToLocString(
          "Eng:Support rules_" +
          "Ru:Правила поддержки_");

        public string Label82 => OsLocalization.ConvertToLocString(
          "Eng:Close_" +
          "Ru:Закрыть_");

        public string Label83 => OsLocalization.ConvertToLocString(
          "Eng: \nDo you want to close a position on the exchange?_" +
          "Ru: \nВы хотите закрыть позицию на бирже?_");

        public string Label84 => OsLocalization.ConvertToLocString(
          "Eng:Server is not active! The operation is not possible!_" +
          "Ru:Сервер не активен! Операция не возможна!_");

        public string Label85 => OsLocalization.ConvertToLocString(
          "Eng:Set_" +
          "Ru:Настроить_");

        public string Label86 => OsLocalization.ConvertToLocString(
          "Eng:Info_" +
          "Ru:Подробнее_");

        public string Label87 => OsLocalization.ConvertToLocString(
         "Eng:If true - then OsEngine stores in the OsData folder all the deal feed it receives. It's very resource intensive! Recommendation - false._" +
         "Ru:Если true - то OsEngine хранит в папке OsData всю ленту сделок которую получает. Это очень ресурсоёмко! Рекомендация - false._");

        public string Label88 => OsLocalization.ConvertToLocString(
         "Eng:Adjusts the number of trades that will be loaded from the file system. It works if the storage of trades is enabled. The more - the harder it will be for the program._" +
         "Ru:Регулирует количество трейдов которые будут загружены из файловой системы. Работает если включено хранение трейдов. Чем больше - тем труднее будет программе._");

        public string Label89 => OsLocalization.ConvertToLocString(
         "Eng:If true - then OsEngine stores in the OsData folder the candlesticks it receives and generates in the process of work. Recommendation - true._" +
         "Ru:Если true - то OsEngine хранит в папке OsData свечи которые получает и формирует в процессе работы. Рекомендация - true._");

        public string Label90 => OsLocalization.ConvertToLocString(
         "Eng:Adjusts the number of candlesticks that will be loaded from the file system. Works if candles storage is enabled. It is recommended to keep at least 200_" +
         "Ru:Регулирует количество свечек которые будут загружены из файловой системы. Работает если включено хранение свечек. Рекомендутся оставлять не менее 200_");

        public string Label91 => OsLocalization.ConvertToLocString(
         "Eng:If true - deals in the deals feed contain the best buy and sell price and their volumes. Loads CPU. Recommendation - false._" +
         "Ru:Если true - сделки в ленте сделок содержат лучшую цену покупки и продажи и их объёмы. Нагружает ЦП. Рекомендация - false._");

        public string Label92 => OsLocalization.ConvertToLocString(
          "Eng:If true - arrays with deals will be automatically cleared inside the program. Recommendation - true._" +
          "Ru:Если true - массивы со сделками будут автоматически очищаться внутри программы. Рекомендация - true._");

        public string Label93 => OsLocalization.ConvertToLocString(
          "Eng:If true - arrays with candlesticks will be automatically cleared inside the program. Recommendation - false._" +
          "Ru:Если true - массивы со свечками будут автоматически очищаться внутри программы. Рекомендация - false._");

        public string Label94 => OsLocalization.ConvertToLocString(
          "Eng:If true - full size marketDepths will be fed from the connector. Recommendation - false._" +
          "Ru:Если true - из коннектора будут подаваться полноразмерные стаканы заявок в роботов. Рекомендация - false._");

        public string Label95 => OsLocalization.ConvertToLocString(
          "Eng:If true - trades with price change will be fed from the server to the robots. Deals with the same price will not be transmitted. It greatly facilitates the work of the program. Recommendation - true._" +
          "Ru:Если true - из сервера в роботов будут подаваться сделки с изменением цены. Сделки с одинаковой ценой транслироваться не будут. Сильно облегчает работу программы. Рекомендовано - true._");

        public string Label96 => OsLocalization.ConvertToLocString(
          "Eng: It takes up to 15 minutes to download tickets via LUA QUIK for all options of all assets in all terms. Until the end of the download, the instruments will not appear in the data settings. Wait for them._" +
          "Ru:На загрузку через LUA QUIK  тикетов для всех опционов всех активов во всех сроках необходимо до 15 минут.До окончания загрузки инструменты в настройках данных не появятся.Ждите их._");

        public string Label97 => OsLocalization.ConvertToLocString(
          "Eng:It takes up to 5 minutes to download other assets via LUA QUIK. Until the download is completed, the tools will not appear in the data settings. Wait for them._" +
          "Ru:На загрузку прочих активов через LUA QUIK необходимо до 5 минут.До окончания загрузки инструменты в настройках данных не появятся.Ждите их._");

        public string Label98 => OsLocalization.ConvertToLocString(
          "Eng:Load set_" +
          "Ru:Загрузить_");

        public string Label99 => OsLocalization.ConvertToLocString(
          "Eng:Save set_" +
          "Ru:Сохранить_");

        public string Label100 => OsLocalization.ConvertToLocString(
          "Eng:Old password_" +
          "Ru:Старый пароль_");

        public string Label101 => OsLocalization.ConvertToLocString(
          "Eng:New password_" +
          "Ru:Новый пароль_");

        public string Label102 => OsLocalization.ConvertToLocString(
          "Eng:No connection to the exchange_" +
          "Ru:Отсутствует подключение к бирже_");

        public string Label103 => OsLocalization.ConvertToLocString(
          "Eng:Password successfully changed_" +
          "Ru:Пароль успешно изменен_");

        public string Label104 => OsLocalization.ConvertToLocString(
          "Eng:Password reset window for Transaq_" +
          "Ru:Окно смены пароля для Transaq_");

        public string Label105 => OsLocalization.ConvertToLocString(
          "Eng:The first time you connect to the transaq, you will be required to change your password to connect. Instructions in FAQ_" +
          "Ru:При первом подключении к транзак будет необходимо сменить пароль для подключения. Инструкции в FAQ_");

        public string Label106 => OsLocalization.ConvertToLocString(
          "Eng:The first time you connect to the transaq, you will be required to change your password to connect. Instructions in FAQ_" +
          "Ru:При первом подключении к транзак будет необходимо сменить пароль для подключения. Инструкции в FAQ_");

        public string Label107 => OsLocalization.ConvertToLocString(
          "Eng:Disables or enables the trading floor. Very much affects the connection speed._" +
          "Ru:Отключает или включает площадку для торговли. Очень сильно влияет на скорость подключения._");

        public string Label108 => OsLocalization.ConvertToLocString(
          "Eng:Update on intraday instrument data. Recommendation: false_" +
          "Ru:Обновление данных по инструментам внутри дня. Рекомендация: false_");

        public string Label109 => OsLocalization.ConvertToLocString(
          "Eng:Client code in the comment_" +
          "Ru:Код клиента в комментарии_");

        public string Label110 => OsLocalization.ConvertToLocString(
          "Eng:Brokers Alor and Sber require the client's portfolio code to be additionally embedded in the comment to the order. _" +
          "Ru:Брокеры Алор и Сбер требуют чтобы в комментарии к ордеру был дополнительно зашит код портфеля клиента. _");

        public string Label111 => OsLocalization.ConvertToLocString(
          "Eng:You need to set up data broadcasting! Go to the data server._" +
          "Ru:Вам необходимо настроить трансляцию данных! Идите в дата сервер. _");

        public string Label112 => OsLocalization.ConvertToLocString(
          "Eng:Portfolio Spot_" +
          "Ru:Portfolio Spot_");

        public string Label113 => OsLocalization.ConvertToLocString(
          "Eng:Portfolio FORTS_" +
          "Ru:Portfolio FORTS_");

        public string Label114 => OsLocalization.ConvertToLocString(
          "Eng:Portfolio currency_" +
          "Ru:Portfolio currency_");

        public string Label115 => OsLocalization.ConvertToLocString(
          "Eng:Portfolio spare_" +
          "Ru:Portfolio spare_");

        public string Label116 => OsLocalization.ConvertToLocString(
          "Eng:Portfolio spare_" +
          "Ru:Portfolio spare_");

        public string Label117 => OsLocalization.ConvertToLocString(
            "Eng:Pin_" +
            "Ru:Закрепить_");

        public string Label118 => OsLocalization.ConvertToLocString(
            "Eng:Unpin_" +
            "Ru:Открепить_");

        public string Label119 => OsLocalization.ConvertToLocString(
            "Eng:Settings window_" +
            "Ru:Окно настроек_");

        public string Label120 => OsLocalization.ConvertToLocString(
            "Eng:Change of order price. Number _" +
            "Ru:Смена цены ордера. Номер _");

        public string Label121 => OsLocalization.ConvertToLocString(
            "Eng:If you enter the client's code here, only this account will be uploaded. The portfolio and transactions will be displayed only for this account. If you trade on the same account, it is advisable to register it here so as not to display unnecessary accounts._" +
            "Ru:Если прописать здесь код клиента, то будет подгружен только данный счет. Отображение портфеля и сделки будут осуществляться только по данному счету. Если торгуете на одном счете, желательно его прописать здесь, чтобы не отображать лишние счета_");

        public string Label122 => OsLocalization.ConvertToLocString(
            "Eng:Value type_" +
            "Ru:Тип переменной_");

        public string Label123 => OsLocalization.ConvertToLocString(
            "Eng:Seconds shift_" +
            "Ru:Сдвиг секунд_");

        public string Label124 => OsLocalization.ConvertToLocString(
            "Eng:Forced start from zero_" +
            "Ru:Перезапуск сборки с нуля_");

        public string Label125 => OsLocalization.ConvertToLocString(
            "Eng:Candles count in day_" +
            "Ru:Кол-во свечей за день_");

        public string Label126 => OsLocalization.ConvertToLocString(
            "Eng:Adaptive days look back_" +
            "Ru:Адаптируем за кол-во дней_");

        public string Label127 => OsLocalization.ConvertToLocString(
           "Eng:Min move volatility mult_" +
           "Ru:Мин. движение. Множитель волатильности_");

        public string Label128 => OsLocalization.ConvertToLocString(
           "Eng:Back move volatility mult_" +
           "Ru:Откат. Множитель волатильности_");

        public string Label129 => OsLocalization.ConvertToLocString(
           "Eng:Vertical segments of volatility_" +
           "Ru:Вертикальных отрезков волатильности_");

        public string Label130 => OsLocalization.ConvertToLocString(
           "Eng:Remove trades from memory_" +
           "Ru:Удалять трейды из памяти_");

        public string Label131 => OsLocalization.ConvertToLocString(
           "Eng:The button opens the window of securities settings that the connector has. Here you can configure price accuracy, volume accuracy, etc._" +
           "Ru:Кнопка открывает окно настроек бумаг, которые есть у коннектора. Здесь можно настроить точность цены, точность объёма и т.д._");

        public string Label132 => OsLocalization.ConvertToLocString(
          "Eng:Connect data_" +
          "Ru:Подключаем данные_");

        public string Label133 => OsLocalization.ConvertToLocString(
          "Eng:First, connect the historical data and connect the robots to it._" +
          "Ru:Сначала подключите исторические данные и подключите к ним роботов._");

        public string Label134 => OsLocalization.ConvertToLocString(
          "Eng:No data_" +
          "Ru:Нет данных_");

        public string Label135 => OsLocalization.ConvertToLocString(
          "Eng:Compare positions_" +
          "Ru:Сравнить позиции_");

        public string Label136 => OsLocalization.ConvertToLocString(
          "Eng:Connection: _" +
          "Ru:Подключение: _");

        public string Label137 => OsLocalization.ConvertToLocString(
          "Eng:Compare positions module_" +
          "Ru:Модуль сравнения позиций_");

        public string Label138 => OsLocalization.ConvertToLocString(
          "Eng:Auto log message on error_" +
          "Ru:Автоматическое сообщение об ошибке_");

        public string Label139 => OsLocalization.ConvertToLocString(
          "Eng:Verification period_" +
          "Ru:Период проверки_");

        public string Label140 => OsLocalization.ConvertToLocString(
          "Eng:Portfolio_" +
          "Ru:Портфель_");

        public string Label141 => OsLocalization.ConvertToLocString(
          "Eng:State_" +
          "Ru:Статус_");

        public string Label142 => OsLocalization.ConvertToLocString(
          "Eng:Robots Long_" +
          "Ru:Роботы Лонг_");

        public string Label143 => OsLocalization.ConvertToLocString(
          "Eng:Robots Short_" +
          "Ru:Роботы Шорт_");

        public string Label144 => OsLocalization.ConvertToLocString(
          "Eng:Robots Common_" +
          "Ru:Роботы Общее_");

        public string Label145 => OsLocalization.ConvertToLocString(
          "Eng:Portfolio Long_" +
          "Ru:Портфель Лонг_");

        public string Label146 => OsLocalization.ConvertToLocString(
          "Eng:Portfolio Short_" +
          "Ru:Портфель Шорт_");

        public string Label147 => OsLocalization.ConvertToLocString(
          "Eng:Portfolio Common_" +
          "Ru:Портфель Общее_");

        public string Label148 => OsLocalization.ConvertToLocString(
          "Eng:Activation_" +
          "Ru:Активация_");

        public string Label149 => OsLocalization.ConvertToLocString(
          "Eng:Scheme_" +
          "Ru:Схема_");

        public string Label150 => OsLocalization.ConvertToLocString(
          "Eng:Orders clearing system_" +
          "Ru:Отзыв ордеров внутри дня_");

        public string Label151 => OsLocalization.ConvertToLocString(
          "Eng:Non-trading periods_" +
          "Ru:Неторговые периоды_");

        public string Label152 => OsLocalization.ConvertToLocString(
          "Eng:Time_" +
          "Ru:Время_");

        public string Label153 => OsLocalization.ConvertToLocString(
          "Eng:On/Off_" +
          "Ru:Вкл/Выкл_");

        public string Label154 => OsLocalization.ConvertToLocString(
          "Eng:Date start_" +
          "Ru:Дата начала_");

        public string Label155 => OsLocalization.ConvertToLocString(
          "Eng:Date end_" +
          "Ru:Дата конца_");

        public string Label156 => OsLocalization.ConvertToLocString(
          "Eng:Create_" +
          "Ru:Создать_");

        public string Label157 => OsLocalization.ConvertToLocString(
          "Eng:Number_" +
          "Ru:Номер_");

        public string Label158 => OsLocalization.ConvertToLocString(
          "Eng:Ignore_" +
          "Ru:Игнор_");

        public string Label159 => OsLocalization.ConvertToLocString(
          "Eng:Add security_" +
          "Ru:Добавить_");

        public string Label160 => OsLocalization.ConvertToLocString(
            "Eng:At this time, the connector will try to connect to the server. The time is indicated by Moscow Time. Format: \"6:50/23:50\"_" +
            "Ru:В данное время коннектор будет пытаться подключиться к серверу. Время указано по МСК. Формат: \"6:50/23:50\"_");

        public string Label161 => OsLocalization.ConvertToLocString(
            "Eng:Count news to save_" +
            "Ru:Хранить новости. Кол-во_");


        public string Label164 => OsLocalization.ConvertToLocString(
          "Eng:Name _" +
          "Ru:Имя _");

        public string Label165 => OsLocalization.ConvertToLocString(
          "Eng:Do you want to remove the connector? Settings will be lost!_" +
          "Ru:Хотите удалить коннектор? Настройки будут утеряны!_");

        public string Label166 => OsLocalization.ConvertToLocString(
          "Eng:Pre-configured connections_" +
          "Ru:Преднастроенные соединения_");

        public string Label167 => OsLocalization.ConvertToLocString(
          "Eng:Number_" +
          "Ru:Номер_");

        public string Label168 => OsLocalization.ConvertToLocString(
          "Eng:Prefix_" +
          "Ru:Приставка_");

        public string Label169 => OsLocalization.ConvertToLocString(
          "Eng:State_" +
          "Ru:Статус_");

        public string Label170 => OsLocalization.ConvertToLocString(
          "Eng:Add new_" +
          "Ru:Добавить_");

        public string Label171 => OsLocalization.ConvertToLocString(
          "Eng:Proxy type_" +
          "Ru:Тип Прокси_");

        public string Label172 => OsLocalization.ConvertToLocString(
          "Eng:Proxy_" +
          "Ru:Прокси_");

        public string Label173 => OsLocalization.ConvertToLocString(
          "Eng:Use proxy_" +
          "Ru:Используем прокси_");

        public string Label174 => OsLocalization.ConvertToLocString(
          "Eng:Auto ping is on_" +
          "Ru:Включить авто пинг_");

        public string Label175 => OsLocalization.ConvertToLocString(
          "Eng:Check ping_" +
          "Ru:Проверить пинг_");

        public string Label176 => OsLocalization.ConvertToLocString(
          "Eng:Check location_" +
          "Ru:Проверить локацию_");

        public string Label177 => OsLocalization.ConvertToLocString(
          "Eng:Ping minutes interval_" +
          "Ru:Интервал пинга. Минут_");

        public string Label178 => OsLocalization.ConvertToLocString(
          "Eng:Ping last time_" +
          "Ru:Время последнего пинга_");

        public string Label179 => OsLocalization.ConvertToLocString(
          "Eng:Proxy hub_" +
          "Ru:Хранилище прокси_");

        public string Label180 => OsLocalization.ConvertToLocString(
          "Eng:Save_" +
          "Ru:Сохранить_");

        public string Label181 => OsLocalization.ConvertToLocString(
          "Eng:Load_" +
          "Ru:Загрузить_");

        public string Label182 => OsLocalization.ConvertToLocString(
          "Eng:Is on_" +
          "Ru:Вкл/выкл_");

        public string Label183 => OsLocalization.ConvertToLocString(
          "Eng:Ip_" +
          "Ru:Ip_");

        public string Label184 => OsLocalization.ConvertToLocString(
          "Eng:Port_" +
          "Ru:Port_");

        public string Label185 => OsLocalization.ConvertToLocString(
          "Eng:Login_" +
          "Ru:Login_");

        public string Label186 => OsLocalization.ConvertToLocString(
          "Eng:Password_" +
          "Ru:Password_");

        public string Label187 => OsLocalization.ConvertToLocString(
          "Eng:Location_" +
          "Ru:Локация_");

        public string Label188 => OsLocalization.ConvertToLocString(
          "Eng:Status_" +
          "Ru:Статус_");

        public string Label189 => OsLocalization.ConvertToLocString(
          "Eng:Ping address_" +
          "Ru:Пинг адрес_");

        public string Label190 => OsLocalization.ConvertToLocString(
          "Eng:Used count_" +
          "Ru:Использован раз_");

        public string Label191 => OsLocalization.ConvertToLocString(
          "Eng:Type of proxy usage. None - none. Auto - auto selection from the list. Manual - you need to specify a number or IP in the following field_" +
          "Ru:Тип использования прокси. None - никак. Auto - авто выбор из списка. Manual - нужно указать номер или IP в следующем поле_");

        public string Label192 => OsLocalization.ConvertToLocString(
          "Eng:The field is used when the proxy selection type is Manual. In the field you should insert the proxy number or IP address_" +
          "Ru:Поле используется при типе выбора прокси Manual. В поле надо вставить номер прокси или IP адрес_");

        public string Label193 => OsLocalization.ConvertToLocString(
          "Eng:Disables or enables the trading floor. Very much affects the connection speed. Trading mode TQBR_" +
          "Ru:Отключает или включает площадку для торговли. Очень сильно влияет на скорость подключения. Режим торгов TQBR_");

        public string Label194 => OsLocalization.ConvertToLocString(
          "Eng:Disables or enables the trading floor. Very much affects the connection speed. Trading mode TQTF, TQIF_" +
          "Ru:Отключает или включает площадку для торговли. Очень сильно влияет на скорость подключения. Режим торгов TQTF, TQIF_");

        public string Label195 => OsLocalization.ConvertToLocString(
          "Eng:Disables or enables the trading floor. Very much affects the connection speed. Trading mode MTQR, SPFEQ_" +
          "Ru:Отключает или включает площадку для торговли. Очень сильно влияет на скорость подключения. Режим торгов MTQR, SPFEQ_");

        public string Label196 => OsLocalization.ConvertToLocString(
          "Eng:You're going to delete the item! Are you sure?_" +
          "Ru:Вы собираетесь удалить элемент! Вы уверены?_");

        public string Label197 => OsLocalization.ConvertToLocString(
          "Eng:Copy trading_" +
          "Ru:Копитрейдинг_");

        public string Label198 => OsLocalization.ConvertToLocString(
          "Eng:Copy trader modules_" +
          "Ru:Модули копитрейдинга_");

        public string Label199 => OsLocalization.ConvertToLocString(
          "Eng:Log_" +
          "Ru:Лог_");

        public string Label200 => OsLocalization.ConvertToLocString(
          "Eng:Type_" +
          "Ru:Тип_");

        public string Label201 => OsLocalization.ConvertToLocString(
         "Eng:Copy trader_" +
         "Ru:Копитрейдер_");

        public string Label202 => OsLocalization.ConvertToLocString(
         "Eng:Base settings_" +
         "Ru:Базовые настройки_");

        public string Label203 => OsLocalization.ConvertToLocString(
         "Eng:Portfolios_" +
         "Ru:Портфели_");

        public string Label204 => OsLocalization.ConvertToLocString(
         "Eng:Robots_" +
         "Ru:Роботы_");

        public string Label205 => OsLocalization.ConvertToLocString(
         "Eng:Long_" +
         "Ru:Лонг_");

        public string Label206 => OsLocalization.ConvertToLocString(
         "Eng:Short_" +
         "Ru:Шорт_");

        public string Label207 => OsLocalization.ConvertToLocString(
         "Eng:Abs_" +
         "Ru:Абс_");

        public string Label208 => OsLocalization.ConvertToLocString(
         "Eng:Master robots_" +
         "Ru:Мастер роботы_");

        public string Label209 => OsLocalization.ConvertToLocString(
         "Eng:Slave connectors and portfolios_" +
         "Ru:Коннекторы и портфели для копирования_");

        public string Label210 => OsLocalization.ConvertToLocString(
         "Eng:Securities_" +
         "Ru:Бумаги_");

        public string Label211 => OsLocalization.ConvertToLocString(
         "Eng:Journal_" +
         "Ru:Журнал_");

        public string Label212 => OsLocalization.ConvertToLocString(
         "Eng:Volume type_" +
         "Ru:Тип объёма_");

        public string Label213 => OsLocalization.ConvertToLocString(
         "Eng:Multiplier_" +
         "Ru:Мультипликатор_");

        public string Label214 => OsLocalization.ConvertToLocString(
         "Eng:Master asset_" +
         "Ru:Мастер ассет_");

        public string Label215 => OsLocalization.ConvertToLocString(
         "Eng:Slave asset_" +
         "Ru:Копи-ассет_");

        public string Label216 => OsLocalization.ConvertToLocString(
         "Eng:Copy type_" +
         "Ru:Тип копирования_");

        public string Label217 => OsLocalization.ConvertToLocString(
         "Eng:Orders type_" +
         "Ru:Тип ордеров_");

        public string Label218 => OsLocalization.ConvertToLocString(
         "Eng:Iceberg count_" +
         "Ru:Кол-во айсбергов_");

        public string Label219 => OsLocalization.ConvertToLocString(
         "Eng:Server_" +
         "Ru:Сервер_");

        public string Label220 => OsLocalization.ConvertToLocString(
         "Eng:Master. Name_" +
         "Ru:Мастер. Имя_");

        public string Label221 => OsLocalization.ConvertToLocString(
         "Eng:Master. Class_" +
         "Ru:Мастер. Класс_");

        public string Label222 => OsLocalization.ConvertToLocString(
         "Eng:Slave. Name_" +
         "Ru:Slave. Имя_");

        public string Label223 => OsLocalization.ConvertToLocString(
         "Eng:Slave. Class_" +
         "Ru:Slave. Класс_");

        public string Label224 => OsLocalization.ConvertToLocString(
         "Eng:Select_" +
         "Ru:Выбрать_");

        public string Label225 => OsLocalization.ConvertToLocString(
         "Eng:Select new slave portfolio_" +
         "Ru:Выберите новый копи-портфель_");

        public string Label226 => OsLocalization.ConvertToLocString(
         "Eng:To add a new slave portfolio, you need to connect at least one trade server_" +
         "Ru:Для добавления нового копи-портфеля нужно подключить хотя бы один торговый коннектор_");

        public string Label227 => OsLocalization.ConvertToLocString(
         "Eng:Min qty in currency_" +
         "Ru:Мин объём в валюте_");

        public string Label228 => OsLocalization.ConvertToLocString(
          "Eng:Additional settings_" +
          "Ru:Дополнительные настройки_");

        public string Label229 => OsLocalization.ConvertToLocString(
         "Eng:Show journal_" +
         "Ru:Открыть журнал_");

        public string Label230 => OsLocalization.ConvertToLocString(
         "Eng:Volume settings_" +
         "Ru:Объёмы дублирования_");

        public string Label231 => OsLocalization.ConvertToLocString(
         "Eng:Errors reaction_" +
         "Ru:Реакция на ошибки_");

        public string Label232 => OsLocalization.ConvertToLocString(
         "Eng:Max fail orders_" +
         "Ru:Макс. ошибок ордеров_");

        public string Label233 => OsLocalization.ConvertToLocString(
         "Eng:Fail orders now_" +
         "Ru:Ошибок ордеров сейчас_");

        public string Label234 => OsLocalization.ConvertToLocString(
         "Eng:Stop module after N orders errors_" +
         "Ru:Остановить копировщик после N ошибок_");

        public string Label235 => OsLocalization.ConvertToLocString(
         "Eng:Iceberg delay mls_" +
         "Ru:Задержка в млс_");

        public string Label236 => OsLocalization.ConvertToLocString(
         "Eng:Time delay. Sec_" +
         "Ru:Задержка в секундах_");

        public string Label237 => OsLocalization.ConvertToLocString(
         "Eng:All positions will be closed. The copier will be disabled. Are you sure?_" +
         "Ru:Все позиции будут закрыты. Копировщик будет отключен. Вы уверены?_");

        public string Label238 => OsLocalization.ConvertToLocString(
         "Eng:The copier's log will be cleared. The copier will be disabled. Are you sure?_" +
         "Ru:Журнал копировщика будет очищен. Копировщик будет отключен. Вы уверены?_");

        public string Label239 => OsLocalization.ConvertToLocString(
         "Eng:Delete all positions_" +
         "Ru:Удалить позиции_");

        public string Label240 => OsLocalization.ConvertToLocString(
         "Eng:Close all positions_" +
         "Ru:Закрыть позиции_");

        public string Label241 => OsLocalization.ConvertToLocString(
         "Eng:Non trade periods_" +
         "Ru:Неторговые периоды_");

        public string Label242 => OsLocalization.ConvertToLocString(
         "Eng:Check data feed on disconnect_" +
         "Ru:Следить за разрывами связи дополнительно_");

        public string Label243 => OsLocalization.ConvertToLocString(
         "Eng:Monitor the receipt of market depths and a tape of transactions for each signed security. In case of interruption, restart the connector. Increases the CPU load!_" +
         "Ru:Следить за поступлением стаканов и ленты сделок по каждому подписанному инструменту. В случае прерывания - перезапускать коннектор. Увеличивает нагрузку на ЦП!_");

        public string Label244 => OsLocalization.ConvertToLocString(
         "Eng:The data set was found _" +
         "Ru:Найден сет данных _");

        public string Label245 => OsLocalization.ConvertToLocString(
         "Eng:Server removed_" +
         "Ru:Сервер удалён_");

        public string Label246 => OsLocalization.ConvertToLocString(
         "Eng:Public key. This can be found on the exchange's website in the API section_" +
         "Ru:Публичный ключ. Выписывается на сайте биржи в разделе API_");

        public string Label247 => OsLocalization.ConvertToLocString(
         "Eng:Private key. This can be found on the exchange's website in the API section_" +
         "Ru:Приватный ключ. Выписывается на сайте биржи в разделе API_");

        public string Label248 => OsLocalization.ConvertToLocString(
         "Eng:MainNet is suitable for most countries. Users from the Netherlands, Kazakhstan, and Turkey select the appropriate server. If your country is not listed, select MainNet. Demo is a demo server where you can trade on a virtual account. For demo use, you need separate public and private keys_" +
         "Ru:MainNet подходит для большинства стран. Пользователи из Нидерландов, Казахстана, Турции выбирают соответствующий им сервер. Если вашей страны нет в списке, значит выбираем MainNet. Demo - демонстрационный сервер, где можно поторговать на виртуальном счете. Для демо нужно выписывать отдельные публичный и приватный ключи_");

        public string Label249 => OsLocalization.ConvertToLocString(
         "Eng:Selecting a Margin Mode. Cross Margin or Isolated_" +
         "Ru:Выбор режима маржи. Кросс-маржа или изолированная_");

        public string Label250 => OsLocalization.ConvertToLocString(
         "Eng:Selecting a hedging mode. If True - the hedging mode is enabled; if False - the one-way mode is enabled_" +
         "Ru:Выбор режима хеджирования. Если True - то включен режим хеджирования, если False - включен односторонний режим_");

        public string Label251 => OsLocalization.ConvertToLocString(
         "Eng:Set leverage from 1 to the maximum allowed by the exchange. Works only for linear futures. If left blank, the leverage you set on the exchange is used_" +
         "Ru:Устанавливаем кредитное плечо от 1 до максимально разрешенного биржей. Работает только для линейных фьючерсов. Если поле оставить пустым, то используется плечо, которое вы установили на бирже_");

        public string Label252 => OsLocalization.ConvertToLocString(
        "Eng:If True, we request information on open interest, funding, and volume24. It should also be True if you're using options. If you're not using this data, it's recommended to set it to False_" +
        "Ru:Если True - то запрашиваем информацию по открытому интересу, фандингу, объему24. А так же должно быть True, если вы задействуете опционы. Если вы не используйте эти данные, то рекомендуется установить False_");

        public string Label253 => OsLocalization.ConvertToLocString(
         "Eng:If True, we request options. If you don't use them, we recommend setting it to False_" +
         "Ru:Если True - то запрашиваем опционы. Если вы их не используйте, то ремендуется установить False_");

        public string Label254 => OsLocalization.ConvertToLocString(
         "Eng:Selection of perpetual futures. USDT - USDT-M perpetual futures, where the stablecoin USDT is used as margin (collateral) and the currency for calculating profit and loss. COIN - COIN-M perpetual futures, where the underlying cryptocurrency (e.g., BTC or ETH) serves as both collateral and the currency for calculating profit and loss_" +
         "Ru:Выбор бессрочных фьючерсов. USDT - бессрочные фьючерсы USDT-M, где в качестве маржи (залога) и валюты для расчета прибыли и убытков используется стейблкоин USDT. COIN - бессрочные фьючерсы COIN-M, где базовой криптовалютой (например, BTC или ETH) выступает и залог, и валюта расчета прибыли и убытков_");

        public string Label255 => OsLocalization.ConvertToLocString(
        "Eng:Select a hedging mode. If True, hedging mode is enabled; if False, one-way mode is enabled_" +
        "Ru:Выбор режима хеджирования. Если True - то включен режим хеджирования, если False - включен односторонний режим_");

        public string Label256 => OsLocalization.ConvertToLocString(
         "Eng:Set leverage from 1 to the maximum allowed by the exchange_" +
         "Ru:Устанавливаем кредитное плечо от 1 до максимально разрешенного биржей_");

        public string Label257 => OsLocalization.ConvertToLocString(
         "Eng:Enables or disables the netting mode. It is recommended to trade on accounts with the netting mode. By default, true_" +
         "Ru:Включает или отключает режим неттинга. Рекомендуется торговать на счетах с режимом неттинг. По умолчанию true_");

        public string Label258 => OsLocalization.ConvertToLocString(
         "Eng:Upload papers only from market watch. True mode is recommended_" +
         "Ru:Загружать бумаги только из обзора рынка. Рекомендуется использовать true_");

        public string Label259 => OsLocalization.ConvertToLocString(
         "Eng:Build a market depth from ticks. Some brokers do not provide a market depth, so the glass will be built from the bid and ask ticks._" +
         "Ru:Строить стакан из тиков. Некоторые брокеры не предоставляют стакан, поэтому стакан будет строиться из тиков bid и ask_");

        public string Label260 => OsLocalization.ConvertToLocString(
         "Eng:The currency of the deposit in which the cost of the price step should be calculated_" +
         "Ru:Валюта депозита в которой необходимо считать стоимость шага цены_");

        public string Label261 => OsLocalization.ConvertToLocString(
         "Eng:Count the cost of the price step in points. If the parameter is enabled, the cost will be calculated in points. If disabled, the profit will be calculated in the current deposit currency via the USD cross-rate. This parameter is important, so you need to make sure that the cost of the price step is calculated correctly!_" +
         "Ru:Считать стоимость шага цены в пунктах. Если параметр включен, то стоимость будет считаться в пунктах. Если выключен, профит будет считаться в текущей валюте депозита через кросс-курс USD. Данный параметр важен, поэтому необходимо самостоятельно убедиться, что стоимость шага цены рассчитана правильно!_");

        public string Label262 => OsLocalization.ConvertToLocString(
         "Eng:Includes a currency trading platform_" +
         "Ru:Включает площадку для торговли валютой_");

        public string Label263 => OsLocalization.ConvertToLocString(
         "Eng:Includes a platform for trading commodities_" +
         "Ru:Включает площадку для торговли сырьевыми товарами_");

        public string Label264 => OsLocalization.ConvertToLocString(
         "Eng:Includes a platform for trading funds_" +
         "Ru:Включает площадку для торговли фондами_");

        public string Label265 => OsLocalization.ConvertToLocString(
         "Eng:It includes a platform for trading other instruments, such as stocks._" +
         "Ru:Включает площадку для торговли другими инструментами, например акциями_");

        public string Label266 => OsLocalization.ConvertToLocString(
         "Eng:IP address of the Expert advisor. It is recommended to run the MT5 terminal and OsEngine on the same local machine_" +
         "Ru:IP адрес советника. Рекомендуется запускать терминал МТ5 и OsEngine на одной локальной машине_");

        public string Label267 => OsLocalization.ConvertToLocString(
         "Eng:Expert advisor port. It is recommended to run the MT5 terminal and OsEngine on the same local machine_" +
         "Ru:Порт советника. Рекомендуется запускать терминал МТ5 и OsEngine на одной локальной машине_");

        public string Label268 => OsLocalization.ConvertToLocString(
        "Eng:A demo server where you can trade on a virtual account. If True, demo mode is enabled; if False, it's disabled. Separate public and private keys are required for demo mode_" +
        "Ru:Демонстрационный сервер, где можно поторговать на виртуальном счете. Если True - то демо режим включен, если False - выключен. Для демо нужно выписывать отдельные публичный и приватный ключи_");

        public string Label269 => OsLocalization.ConvertToLocString(
        "Eng:If True, we request information on volume24. If you do not use this data, it is recommended to set it to False_" +
        "Ru:Если True - то запрашиваем информацию по объему24. Если вы не используйте эти данные, то рекомендуется установить False_");

        public string Label270 => OsLocalization.ConvertToLocString(
        "Eng:If True, we request information on open interest, funding, and volume24. If you're not using this data, it's recommended to set it to False_" +
        "Ru:Если True - то запрашиваем информацию по открытому интересу, фандингу, объему24. Если вы не используйте эти данные, то рекомендуется установить False_");

        public string Label271 => OsLocalization.ConvertToLocString(
         "Eng:Passphrase. This is written down on the exchange's website in the API section when you generate keys_" +
         "Ru:Кодовая фраза. Выписывается на сайте биржи в разделе API, когда создаете ключи_");

        public string Label272 => OsLocalization.ConvertToLocString(
         "Eng:Id. This can be found on the exchange's website in the API section_" +
         "Ru:Id. Выписывается на сайте биржи в разделе API_");

        public string Label273 => OsLocalization.ConvertToLocString(
         "Eng:Choosing a trading mode. Spot or margin_" +
         "Ru:Выбор режима торговли. Спот или маржин_");

        public string Label274 => OsLocalization.ConvertToLocString(
         "Eng:Selecting a margin currency_" +
         "Ru:Выбор маржинальной валюты_");

        public string Label275 => OsLocalization.ConvertToLocString(
         "Eng:Selecting a server for trading. Live or test trading. A separate account and API keys are created for each server_" +
         "Ru:Выбор сервера для торговли. Реальная торговля или тестовая. Для каждого сервера создается отдельный аккаунт и api ключи_");

        public string Label276 => OsLocalization.ConvertToLocString(
         "Eng:If True, we use the Post Only order type. This is only for limit orders. Post Only is an order type that guarantees that your order will be placed in the order book as a maker and will not be executed as a taker_" +
         "Ru:Если True - то используем тип ордера Post Only. Доступно только для лимитных ордеров. Post Only — это тип ордера, который гарантирует, что ваш ордер будет размещен в книги заявок как maker и не исполнится как taker_");

        public string Label277 => OsLocalization.ConvertToLocString(
         "Eng:User ID. Assigned to each registered user on the exchange._" +
         "Ru:UID пользователя. Присваивается каждому зарегистрированному пользователю на бирже_");

        public string Label278 => OsLocalization.ConvertToLocString(
         "Eng:Max spread to build candles_" +
         "Ru:Max спред для свечек_");

        public string Label279 => OsLocalization.ConvertToLocString(
         "Eng:Max spread limit is on_" +
         "Ru:Включить ограничение_");

        public string Label280 => OsLocalization.ConvertToLocString(
         "Eng:Max spread value %_" +
         "Ru:Max ширина спреда %_");

        public string Label281 => OsLocalization.ConvertToLocString(
         "Eng:The button opens the non-trading periods settings window for the connector. By selecting a non-trading period, the connector will ignore incoming data about trades and market depth. PC time is used as the control time!_" +
         "Ru:Кнопка открывает окно настроек неторговых периодов для коннектора. Выбрав неторговый период, коннектор будет игнорировать поступающие данные о трейдах и стакана. В качестве контролького времени используется время ПК!_");

        public string Label282 => OsLocalization.ConvertToLocString(
         "Eng:Shifts the time of candles, trades, market depth, and orders to a specific time._" +
         "Ru:Сдвигает время свечей, сделок, стакана и ордеров на определенное кол-во часов._");

        public string Label283 => OsLocalization.ConvertToLocString(
         "Eng:Connection terminated. No API Key. You must specify the api token. You can get it on the T-Invest website._" +
         "Ru:Соединение прервано. Токена API нет. Необходимо указать токен api. Вы можете получить его на веб-сайте Т-Инвестиции_");

        public string Label284 => OsLocalization.ConvertToLocString(
         "Eng:Start T-Invest connection_" +
         "Ru:Запускаем подключение к Т-Инвестиции_");

        public string Label285 => OsLocalization.ConvertToLocString(
         "Eng:Start T-Invest connection_" +
         "Ru:Запускаем подключение к Т-Инвестиции_");

        public string Label286 => OsLocalization.ConvertToLocString(
         "Eng:The standard reconnect procedure has been started. Connection will be restored in one minute. Reason is Delay in response from the API server. Stream _" +
         "Ru:Запущена процедура штатного переподключения. Через минуту связь восстановится. Причина в задержка с ответом от сервера API. Поток _");

        public string Label287 => OsLocalization.ConvertToLocString(
         "Eng:Securities loaded. Count_" +
         "Ru:Бумаги для торгов подгружены. Количество_");

        public string Label288 => OsLocalization.ConvertToLocString(
        "Eng:An error occurred in the security request method. Reconnect the connector. This is most likely a connection issue with the internet, and everything will be fine. If this happens again, please provide the following error message to the terminal support team _" +
        "Ru:Ошибка в методе запроса бумаг. Переподключаем коннектор. Скорее всего это разрыв связи интернет и всё будет хорошо через минуту. Если это повторится, текст ошибки для поддержки терминала _");

        public string Label289 => OsLocalization.ConvertToLocString(
         "Eng:Error in the initial API connection method. Reconnect the connector. This is most likely a network connection issue, and everything will be fine in a minute. If this happens again, please provide the following error message to the terminal support team _" +
         "Ru:Ошибка в методе первичного подключения к АПИ. Переподключаем коннектор. Скорее всего это разрыв связи интернет и всё будет хорошо через минуту. Если это повторится, текст ошибки для поддержки терминала _");

        public string Label290 => OsLocalization.ConvertToLocString(
         "Eng:Error in the get portfolio method. Reconnect the connector. This is most likely a network connection issue, and everything will be fine in a minute. If this happens again, please provide the following error message to the terminal support team _" +
         "Ru:Ошибка в методе запроса портфеля. Переподключаем коннектор. Скорее всего это разрыв связи интернет и всё будет хорошо через минуту. Если это повторится, текст ошибки для поддержки терминала _");

        public string Label291 => OsLocalization.ConvertToLocString(
         "Eng:An error occurred while placing an order. Most likely, the error text contains the reason for the error. Error _" +
         "Ru:Ошибка при выставлении ордера. _");

        public string Label292 => OsLocalization.ConvertToLocString(
         "Eng:Numerous attempts to withdraw the order. _" +
         "Ru:Многочисленная попытка отозвать ордер.  _");

        public string Label293 => OsLocalization.ConvertToLocString(
         "Eng:An error occurred while cancel an order. Most likely, the error text contains the reason for the error. Error _" +
         "Ru:Ошибка при отзыве ордера. _");

        public string Label294 => OsLocalization.ConvertToLocString(
         "Eng:The GRPC API stream has an error. Restart the connection. This will take less than a minute and everything is probably fine. If the error happens again, you should contact support. Stream name _" +
         "Ru:Стрим GRPC API выдал ошибку. Перезапускаем подключение. Это займёт меньше минуты и скорее всего всё в порядке. Если ошибка повторяется непрерывно, надо обратиться в поддержку. Имя стрима _");

        public string Label295 => OsLocalization.ConvertToLocString(
         "Eng:A soft re-subscription to the GRPC stream has been detected. No connector restart is required. Stream _" +
         "Ru:Зафиксирована мягкая переподписка на стрим GRPC. Перезапуск коннектора не требуется. Стрим _");

        public string Label296 => OsLocalization.ConvertToLocString(
         "Eng:Reconnecting the terminal to the T-Investments API. Several reconnections per day are normal. If you see this constantly, it is recommended to contact support. You can view the details of the program's operation in the connector log._" +
         "Ru:Переподключаем терминал к АПИ Т-Инвестиции, это занимает минуту. Несколько переподключений в день норма. Если Вы видите это постоянно, рекомендуется написать в поддержку. Подробности работы программы первично можно посмотреть в логе коннектора. _");

        public string Label297 => OsLocalization.ConvertToLocString(
         "Eng:Security Subscribe error. Sending to next attempt. Attempt number_" +
         "Ru:Ошибка в подписке бумаги. Отправляем на следующую попытку. Попытка номер _");

        public string Label298 => OsLocalization.ConvertToLocString(
         "Eng:Security Subscribe error. After three attempts, we still haven't subscribed. We're going to reconnect the connector. Security _" +
         "Ru:Ошибка в подписке бумаги. После трёх попыток всё ещё не подписались. Уходим на переподключение коннектора. Бумага _");

        public string Label299 => OsLocalization.ConvertToLocString(
         "Eng:Unfortunately, Windows 7 does not support this connector. You need to update your operating system to version 10 or higher. _" +
         "Ru:К сожалению Windows 7, данный коннектор не поддерживает. Вам надо обновить операционную систему до 10 версии или выше. _");

        public string Label300 => OsLocalization.ConvertToLocString(
         "Eng:Your connection token does not support trading operations. You need to issue a new token on the T-Investments website. Select the \"Trading\" option. Then connect using the new token. _" +
         "Ru:Ваш токен подключения не поддерживает торговые операции. Необходимо выписать новый токен на сайте Т-Инвестиции. Указав галочку ТОРГОВЛЯ. И подключаться через него. _");

        public string Label301 => OsLocalization.ConvertToLocString(
         "Eng:There is not enough money in the portfolio for the operation _" +
         "Ru:На счёте недостаточно средств для операции. _");

        public string Label302 => OsLocalization.ConvertToLocString(
         "Eng:The price is too high_" +
         "Ru:Цена слишком высока _");

        public string Label303 => OsLocalization.ConvertToLocString(
         "Eng:Price_" +
         "Ru:Цена_");

        public string Label304 => OsLocalization.ConvertToLocString(
         "Eng:The price is outside the limits_" +
         "Ru:Цена за пределами лимита по инструменту_");

        public string Label305 => OsLocalization.ConvertToLocString(
         "Eng:Unable to download the list of securities. We are reconnecting the connector. This may be a temporary issue due to a lack of internet connection, and the connection will be restored in a few minutes. Or you have blocked requests to the Internet. Try to run the application from the Administrator or disable the antivirus_" +
         "Ru:Не удаётся скачать список бумаг. Уходим на переподключение коннектора. Это может быть разовая проблема из-за отсутствия интернета, тогда через пару минут связь восстановится. Либо у Вас заблокированы запросы в Интернет. Пробуйте запустить приложение от Администратора или отключить антивирус_");

        public string Label306 => OsLocalization.ConvertToLocString(
         "Eng:If true is enabled, all downloaded papers will be saved to a file the first time the connector is started, and the next time the connector is restarted within 1 hour, the data will be downloaded from the file. If false, the data will be loaded from the MT5 terminal each time. Use true when the broker provides several thousand securities for trading._" +
         "Ru:Если включен true, то при первом запуске коннектора все загруженные бумаги будут записаны в файл и при следующих запусках коннектора в течении 1 часа данные будут загружены из файла. Если false, то каждый раз данные будут грузиться с терминала МТ5. Используйте true когда брокер предоставляет несколько тысяч бумаг для торгов._");

        public string Label307 => OsLocalization.ConvertToLocString(
          "Eng:Trading mode_" +
          "Ru:Режим торгов_");

        public string Label308 => OsLocalization.ConvertToLocString(
          "Eng:Trading mode on the Moscow Stock Exchange. Affects the display of the portfolio, accounts and positions_" +
          "Ru:Режим торгов на Московской бирже. Влияет на отображение портфеля, счетов и позиций_");

        public string Label309 => OsLocalization.ConvertToLocString(
          "Eng:Full logging of user's orders and trades. Records all the statuses of orders and trades that came from the exchange._" +
          "Ru:Полное логирование ордеров и трейдов пользователя. Записывает все статусы ордеров и трейдов, которые пришли с биржи._");

        public string Label310 => OsLocalization.ConvertToLocString(
          "Eng:The port of the Quik server to connect to. This port is specified in the config.json in the lua folder_" +
          "Ru:Порт сервера квик, к которому осуществляется подключение. Данный порт прописан в файле config.json в lua папке_");

        public string Label311 => OsLocalization.ConvertToLocString(
          "Eng:If true, then the portfolio loads only signed securities. If false, the portfolio is loaded for all available securities. Some brokers have instruments with the same name, which may cause the portfolio to load incorrectly. In such cases, the true setting is recommended._" +
          "Ru:Если true, то позиции по бумагам будут подгружаться только из тех бумаг, на которые подписаны роботы. Если false, то портфель подгружается по всем доступным бумагам. Некоторые брокеры имеют инструменты с одинаковым названием, из за этого портфель может неправильно подгружаться, для таких случаев рекомендуется настройка true_");

        public string Label312 => OsLocalization.ConvertToLocString(
          "Eng:Account and client code separator in the portfolio. The portfolio consists of a trading account and a client code. A special symbol is used for separation. For the L01-00000F00 account, the separator is a - sign. In this parameter, you need to put a sign other than the one used in the trading account, for example +. The result should be a portfolio L01-00000F00+11111 (11111 is the client's code). If you specify more than one character in the parameter, only the first one will be used._" +
          "Ru:Разделитель счета и клиентского кода в портфеле. Портфель состоит из торгового счета и клиентского кода. Для разделения используется специальный символ. Для счета L01-00000F00 разделитель знак -. В данном параметре нужно ставить знак отличный от того, что используется в торговом счете, например +. В итоге должен получиться портфель L01-00000F00+11111 (11111 это код клиента). Если прописать в параметре больше одного символа, то будет использоваться только первый._");

        public string Label313 => OsLocalization.ConvertToLocString(
          "Eng:Important! No trading periods!_" +
          "Ru:ВАЖНО! Неторговые периоды!_");

        public string Label314 => OsLocalization.ConvertToLocString(
          "Eng:Are you sure you want to clear the log? Data will be lost!_" +
          "Ru:Вы уверены что хотите очистить лог? Данные будут потеряны!_");

        public string Label315 => OsLocalization.ConvertToLocString(
          "Eng:Reconnects the connector with No order. If the Transit server sends an order with the inactive status (the status is not known due to problems with communication with the exchange), then such an order is marked with the None status and is considered lost. Transaq Connector does not have a method for requesting orders, so the only way to request this order is to reconnect the connector._" +
          "Ru:Переподключает коннектор при None ордере. Если сервер Транзак присылает ордер со статусом inactive (Статус не известен из-за проблем со связью с биржей), то такой ордер помечается статусом None и считается потерянным. У Transaq Connector нет метода для запроса ордеров, поэтому единственный способ запросить данный ордер это переподключение коннектора_");

        public string Label316 => OsLocalization.ConvertToLocString(
          "Eng:Expiration_" +
          "Ru:Экспирация_");

        public string Label317 => OsLocalization.ConvertToLocString(
          "Eng:Strike_" +
          "Ru:Страйк_");

        public string Label318 => OsLocalization.ConvertToLocString(
          "Eng:There are no portfolio numbers in the GetAccountesReques. request. There is an internet error, a sandbox token has been issued, or a new portfolio has been created and you need to wait a few hours._" +
          "Ru:Нет номеров портфелей в запросе GetAccountesReques. Ошибка интернета, выписан токен песочницы или создан новый портфель и нужно подождать несколько часов._");

        public string Label319 => OsLocalization.ConvertToLocString(
          "Eng:You do not have permission to trade this instrument. You need to pass tests in your broker's personal account._" +
          "Ru:У Вас нет разрешения торговать этот инструмент. Нужно проходить тесты в личном кабинете брокера._");

        public string Label320 => OsLocalization.ConvertToLocString(
          "Eng:Do you want to delete the security? All data will be lost!_" +
          "Ru:Хотите удалить торговый инструмент? Все данные будут утеряны! _");

        public string Label321 => OsLocalization.ConvertToLocString(
          "Eng:The connector is being forced to restart_" +
          "Ru:Запущена процедура принудительного перезапуска коннектора _");

        public string Label322 => OsLocalization.ConvertToLocString(
          "Eng:Failed to load candles. The T-Investments server is not available. Restarting the connector_" +
          "Ru:Не удалось загрузить свечи. Сервер Т-Инвестиции не доступен.  Перезапускаем коннектор _");

        public string Label323 => OsLocalization.ConvertToLocString(
          "Eng:Error while loading securities. The T-Investments server is not available. The connector has been restarted. Cheburnet is offline_" +
          "Ru:Ошибка при загрузке инструментов. Сервер Т-Инвестиции не доступен. Коннектор отправлен на перезапуск. Чебурнет перегружен... _");

        public string Label324 => OsLocalization.ConvertToLocString(
        "Eng:If set to True, similar servers will share a common request counter to avoid exceeding API limits_" +
        "Ru:Если True - то аналогичные сервера будут иметь общий счетчик запросов (чтобы не выходить за пределы API лимитов)_");





        public string LabelCommissionType => OsLocalization.ConvertToLocString(
            "Eng:Commission type_" +
            "Ru:Тип комиссии_");

        public string LabelCommissionValue => OsLocalization.ConvertToLocString(
            "Eng:Commission value_" +
            "Ru:Значение комиссии_");

        public string TitleServerMasterUi => OsLocalization.ConvertToLocString(
            "Eng:Router_" +
            "Ru:Роутер_");

        public string TabItem1 => OsLocalization.ConvertToLocString(
            "Eng: Servers _" +
            "Ru: Подключения _");

        public string TabItem2 => OsLocalization.ConvertToLocString(
            "Eng: Logging_" +
            "Ru: Логирование _");

        // Servers

        public string Message6 => OsLocalization.ConvertToLocString(
            "Eng:Connection established_" +
            "Ru:Соединение установлено_");

        public string Message7 => OsLocalization.ConvertToLocString(
            "Eng:Connection status changed_" +
            "Ru:Изменилось состояние соединения_");

        public string Message8 => OsLocalization.ConvertToLocString(
            "Eng:Connection activation procedure started_" +
            "Ru:Запущена процедура активации подключения_");

        public string Message9 => OsLocalization.ConvertToLocString(
            "Eng:Disconnection procedure started_" +
            "Ru:Запущена процедура отключения подключения_");

        public string Message10 => OsLocalization.ConvertToLocString(
            "Eng:Create a candle manager_" +
            "Ru:Создаём менеджер свечей_");

        public string Message11 => OsLocalization.ConvertToLocString(
            "Eng:CRITICAL ERROR. Reconnect_" +
            "Ru:КРИТИЧЕСКАЯ ОШИБКА. Реконнект_");

        public string Message12 => OsLocalization.ConvertToLocString(
            "Eng:Connection lost_" +
            "Ru:Соединение разорвано_");

        public string Message13 => OsLocalization.ConvertToLocString(
            "Eng:In incoming securities, missing NameId_" +
            "Ru:Во входящих бумагах, отсутствуют NameId_");

        public string Message14 => OsLocalization.ConvertToLocString(
            "Eng:Security _" +
            "Ru:Инструмент _");

        public string Message15 => OsLocalization.ConvertToLocString(
            "Eng:TimeFrame _" +
            "Ru:Таймфрейм _");

        public string Message16 => OsLocalization.ConvertToLocString(
            "Eng: successfully connected to receive data and listen to candles_" +
            "Ru: успешно подключен на получение данных и прослушивание свечек_");

        public string Message17 => OsLocalization.ConvertToLocString(
            "Eng:Order _" +
            "Ru:Ордер № _");

        public string Message18 => OsLocalization.ConvertToLocString(
            "Eng: can not be set because less than one minute has passed since the server was turned on_" +
            "Ru: не может быть выставлен, т.к. с времени предыдущего включения сервера прошло менее одной минуты_");

        public string Message19 => OsLocalization.ConvertToLocString(
            "Eng:Send Order. Price - _" +
            "Ru:Выставлен ордер, цена - _");

        public string Message20 => OsLocalization.ConvertToLocString(
            "Eng: Side - _" +
            "Ru: Сторона - _");

        public string Message21 => OsLocalization.ConvertToLocString(
            "Eng: Volume - _" +
            "Ru: Объём - _");

        public string Message22 => OsLocalization.ConvertToLocString(
            "Eng: Security - _" +
            "Ru: Инструмент - _");

        public string Message23 => OsLocalization.ConvertToLocString(
            "Eng: Number - _" +
            "Ru: Номер - _");

        public string Message24 => OsLocalization.ConvertToLocString(
            "Eng: Cancel order - _" +
            "Ru: Отзываем ордер - _");

        public string TitleAServerParametrUi => OsLocalization.ConvertToLocString(
            "Eng:Connection settings _" +
            "Ru:Настройка подключения _");

        public string GridColumn1 => OsLocalization.ConvertToLocString(
            "Eng:Parameter name_" +
            "Ru:Название параметра_");

        public string GridColumn2 => OsLocalization.ConvertToLocString(
            "Eng:Value_" +
            "Ru:Значение_");

        public string TabItem3 => OsLocalization.ConvertToLocString(
            "Eng: Settings _" +
            "Ru: Настройки _");

        public string TabItem4 => OsLocalization.ConvertToLocString(
            "Eng: Logging _" +
            "Ru: Логирование _");

        public string ButtonConnect => OsLocalization.ConvertToLocString(
            "Eng:Connect_" +
            "Ru:Подключить_");

        public string ButtonDisconnect => OsLocalization.ConvertToLocString(
            "Eng:Disconnect_" +
            "Ru:Отключить_");

        // оптимизатор / тестер

        public string Message25 => OsLocalization.ConvertToLocString(
            "Eng:Not a single set was found in the Data folder. Test server will not work_" +
            "Ru:В папке Data не обнаружено ни одного сета. Тестовый сервер не будет работать _");

        public string Message26 => OsLocalization.ConvertToLocString(
            "Eng:Set was found - _" +
            "Ru:Найден сет- _");

        public string Message27 => OsLocalization.ConvertToLocString(
            "Eng:Load new Data Set - _" +
            "Ru:Подключаем новый сет данных- _");

        public string Message28 => OsLocalization.ConvertToLocString(
            "Eng:Loading of security is interrupted. There are no loaded data in the set._" +
            "Ru:Загрузка бумаг прервана. В указанном сете нет загруженных инструментов._");

        public string Message29 => OsLocalization.ConvertToLocString(
            "Eng:No relevant data was found in the repository. Security-_" +
            "Ru:В хранилище не найдены соответствующие данные. Бумага- _");

        public string Message30 => OsLocalization.ConvertToLocString(
            "Eng:Type -_" +
            "Ru:Тип данных - _");

        public string Message31 => OsLocalization.ConvertToLocString(
            "Eng:Error in data format inside data file_" +
            "Ru:Ошибка в формате данных внутри файла с данными _");

        public string Message32 => OsLocalization.ConvertToLocString(
            "Eng:For the period not a single candle was found. Beginning of period-_" +
            "Ru:За период не найдено ни одной свечи. Начало периода- _");

        public string Message33 => OsLocalization.ConvertToLocString(
            "Eng:End of period-_" +
            "Ru:Конец периода- _");

        public string Message34 => OsLocalization.ConvertToLocString(
            "Eng:For the period not a single trade was found. Beginning of period-_" +
            "Ru:За период не найдено ни однго трейда. Начало периода- _");

        public string Message35 => OsLocalization.ConvertToLocString(
            "Eng:The testing process is start_" +
            "Ru:Включен процесс тестирования с самого начала _");

        public string Message36 => OsLocalization.ConvertToLocString(
            "Eng:No data storage was found._" +
            "Ru:Хранилище с такими данными не обнаружено _");

        public string Message37 => OsLocalization.ConvertToLocString(
            "Eng:Testing completed because the timer has come to an end_" +
            "Ru:Тестирование завершилось т.к. время таймера подошло к концу _");

        public string Message38 => OsLocalization.ConvertToLocString(
            "Eng:Testing completed because no robot is subscribed to server data_" +
            "Ru:Тестирование завершилось т.к. на инструменты сервера не подписан ни один бот_");

        public string Message39 => OsLocalization.ConvertToLocString(
            "Eng:Error in placing orders. An order with this number is already in the system._" +
            "Ru:Ошибка в выставлении ордера. Ордер с таким номером уже есть в системе_");

        public string Message40 => OsLocalization.ConvertToLocString(
            "Eng:Error in placing orders. Server is not active_" +
            "Ru:Ошибка в выставлении ордера. Сервер не активен_");

        public string Message41 => OsLocalization.ConvertToLocString(
            "Eng:Error in placing orders. Bid price is out of range. order.Price -_" +
            "Ru:Ошибка в выставлении ордера. Цена заявки находиться за пределами диапазона. order.Price -_");

        public string Message42 => OsLocalization.ConvertToLocString(
            "Eng:Error in placing orders. Wrong volume. order.Volume -_" +
            "Ru:Ошибка в выставлении ордера. Неправильный объём. order.Volume - _");

        public string Message43 => OsLocalization.ConvertToLocString(
            "Eng:Error in placing orders. Portfolio number not specified_" +
            "Ru:Ошибка в выставлении ордера. Не указан номер портфеля_");

        public string Message44 => OsLocalization.ConvertToLocString(
            "Eng:Error in placing orders. Security name not specified_" +
            "Ru:Ошибка в выставлении ордера. Не указан инструмент_");

        public string Message45 => OsLocalization.ConvertToLocString(
            "Eng:Error in order removal. Server is not active_" +
            "Ru:Ошибка в снятии ордера. Сервер не активен_");

        public string Message46 => OsLocalization.ConvertToLocString(
            "Eng:Error in order removal. There is no such order in the system._" +
            "Ru:Ошибка в снятии ордера. Такого ордера нет в системе_");

        public string Message47 => OsLocalization.ConvertToLocString(
            "Eng:The testing process is interrupted, because no initial test date has been determined_" +
            "Ru:Процесс тестирования прерван, т.к. не определена начальная дата тестирования_");

        public string Message48 => OsLocalization.ConvertToLocString(
            "Eng:Testing stopped. No data is connected_" +
            "Ru:Тестирование остановлено. Не подключены данные_");

        public string Message49 => OsLocalization.ConvertToLocString(
            "Eng:Loading of securities is interrupted. The specified folder does not contain any files._" +
            "Ru:Загрузка бумаг прервана. В указанной папке не содержиться ни одного файла_");

        public string Message50 => OsLocalization.ConvertToLocString(
            "Eng:Load securities_" +
            "Ru:Скачиваем бумаги_");

        public string Message51 => OsLocalization.ConvertToLocString(
            "Eng:Error accessing server. Invalid address or no internet connection._" +
            "Ru:Ошибка доступа к серверу. Не верный адрес или отсутствует интернет соединение_");

        public string Message52 => OsLocalization.ConvertToLocString(
            "Eng:Available securities_" +
            "Ru:Доступно бумаг - _");

        public string Message53 => OsLocalization.ConvertToLocString(
            "Eng:Created portfolio for trading in the emulator _" +
            "Ru:Создан портфель для торговли в эмуляторе  _");

        public string Message54 => OsLocalization.ConvertToLocString(
            "Eng:Start downloading data. Tf _" +
            "Ru:Старт скачивания данных. ТФ  _");

        public string Message55 => OsLocalization.ConvertToLocString(
            "Eng:Finished downloading data. Tf _" +
            "Ru:Закончили скачивание данных. ТФ  _");

        public string Message56 => OsLocalization.ConvertToLocString(
            "Eng:Update trades data for security _" +
            "Ru:Обновляем данные по трейдам для бумаги  _");

        public string Message57 => OsLocalization.ConvertToLocString(
            "Eng: for _" +
            "Ru: за _");

        public string Message58 => OsLocalization.ConvertToLocString(
            "Eng:Update data on candles for security _" +
            "Ru:Обновляем данные по свечам для бумаги _");

        public string Message59 => OsLocalization.ConvertToLocString(
            "Eng:Adress_" +
            "Ru:Адрес_");

        public string Message60 => OsLocalization.ConvertToLocString(
            "Eng:ServerName_" +
            "Ru:Имя сервера_");

        public string Message61 => OsLocalization.ConvertToLocString(
            "Eng:Service name_" +
            "Ru:Имя сервиса_");

        public string Message62 => OsLocalization.ConvertToLocString(
            "Eng:Place_" +
            "Ru:Расположение_");

        public string Message63 => OsLocalization.ConvertToLocString(
            "Eng:User name_" +
            "Ru:User name_");

        public string Message64 => OsLocalization.ConvertToLocString(
            "Eng:Password_" +
            "Ru:Password_");

        public string Message65 => OsLocalization.ConvertToLocString(
            "Eng:No key specified. Connection terminated_" +
            "Ru:Не указан ключ.  Подключение прервано_");

        public string Message66 => OsLocalization.ConvertToLocString(
            "Eng:Error subscribing to account info_" +
            "Ru:Ошибка подписки на аккаунт инфо_");

        public string Message67 => OsLocalization.ConvertToLocString(
            "Eng:Signed up to receive candles_" +
            "Ru:Подписались на получение свечей_");

        public string Message68 => OsLocalization.ConvertToLocString(
            "Eng:Error subscription candles_" +
            "Ru:Ошибка подписки на получение свечей_");

        public string Message69 => OsLocalization.ConvertToLocString(
            "Eng:Successful portfolio request_" +
            "Ru:Успешный запрос портфелей_");

        public string Message70 => OsLocalization.ConvertToLocString(
            "Eng:Portfolios request error_" +
            "Ru:Ошибка запроса портфелей_");

        public string Message71 => OsLocalization.ConvertToLocString(
            "Eng:Securities request error_" +
            "Ru:Ошибка запроса инструментов_");

        public string Message72 => OsLocalization.ConvertToLocString(
            "Eng:The tool request was successful_" +
            "Ru:Запрос инструментов прошел успешно_");

        public string Message73 => OsLocalization.ConvertToLocString(
            "Eng:Subscribe to the marketdepth_" +
            "Ru:Подписались на стакан_");

        public string Message74 => OsLocalization.ConvertToLocString(
            "Eng:MarketDepth subscription error_" +
            "Ru:Ошибка подписки на стакан_");

        public string Message75 => OsLocalization.ConvertToLocString(
            "Eng:Error canceling order. Reason_" +
            "Ru:Ошибка отмены ордера. Причина _");

        public string Message76 => OsLocalization.ConvertToLocString(
            "Eng:Ninja not responding. Probably you have not active script OsEngineConnect in Ninja_" +
            "Ru:Ninja не отвечает. Вероятно у Вас не активен скрипт OsEngineConnect в Ninja _");

        public string Message77 => OsLocalization.ConvertToLocString(
            "Eng:The token cannot be empty! Get a unique access key at_" +
            "Ru:Токен не может быть пустым! Получите уникальный ключ доступа по адресу _");

        public string Message78 => OsLocalization.ConvertToLocString(
            "Eng:Attention! The main stream does not respond for more than a minute!_" +
            "Ru:ВНИМАНИЕ! Основной поток не отвечает больше минуты!_");

        public string Message79 => OsLocalization.ConvertToLocString(
            "Eng:Trades loading started. If this happens for the first time after downloading the program, it may take a few minutes._" +
            "Ru:Включена загрузка тиков. Если это произошло впервые после загрузки программы, это может занять несколько минут._");

        public string Message80 => OsLocalization.ConvertToLocString(
            "Eng:Trades is fully loaded. The server is Activated for further work_" +
            "Ru:Тики полностью загрузились. Сервер Активирован для дальнейшей работы_");

        public string Message81 => OsLocalization.ConvertToLocString(
            "Eng:The excess of the FLOOD control! PENALTIES! Too many requests!_" +
            "Ru:Превышение ФЛУД контроля! ШТРАФЫ! Слишком много заявок!_");

        public string Message82 => OsLocalization.ConvertToLocString(
            "Eng:Path to Quik_" +
            "Ru:Path to Quik_");

        public string Message83 => OsLocalization.ConvertToLocString(
            "Eng:Error. You must specify the location of the Quik_" +
            "Ru:Ошибка. Необходимо указать местоположение Quik_");

        public string Message84 => OsLocalization.ConvertToLocString(
            "Eng:Error. Trans2Quik does not want to connect_" +
            "Ru:Ошибка. Trans2Quik не хочет подключаться _");

        public string Message85 => OsLocalization.ConvertToLocString(
            "Eng:Transe2Quik status change_" +
            "Ru:Transe2Quik изменение статуса _");

        public string Message86 => OsLocalization.ConvertToLocString(
            "Eng:Broker connection status change_" +
            "Ru:Сервер Брокера изменил статус _");

        public string Message87 => OsLocalization.ConvertToLocString(
            "Eng:DDE Server status change_" +
            "Ru:DDE Server изменение статуса_");

        public string Message88 => OsLocalization.ConvertToLocString(
            "Eng:Recorded crossing of trades in the online broadcast._" +
            "Ru:Зафиксирован переход тиков в онЛайн трансляцию._");

        public string Message89 => OsLocalization.ConvertToLocString(
            "Eng: Order execute error _" +
            "Ru: Ошибка выставления заявки_");

        public string Message90 => OsLocalization.ConvertToLocString(
            "Eng:Port_" +
            "Ru:Порт_");

        public string Message91 => OsLocalization.ConvertToLocString(
            "Eng: Order reject successfully_" +
            "Ru: Ордер отозван успешно_");

        public string Message92 => OsLocalization.ConvertToLocString(
            "Eng: Order reject error_" +
            "Ru: Ошибка при отзыве ордера_");

        public string Message93 => OsLocalization.ConvertToLocString(
            "Eng: The loss of order is find. Re_" +
            "Ru: Зафиксирована пропажа ордера. Переподключаемся_");

        public string Message94 => OsLocalization.ConvertToLocString(
            "Eng: Your password has expired. You must change your password_" +
            "Ru: Время действия Вашего пароля истекло. Необходимо изменить пароль_");

        public string Message95 => OsLocalization.ConvertToLocString(
            "Eng: Failed to get the candles. Security _" +
            "Ru: Не удалось получить свечи по инструменту_");

        public string Message96 => OsLocalization.ConvertToLocString(
            "Eng: Incorrect data entered _" +
            "Ru: Введены не верные данные_");

        public string Message97 => OsLocalization.ConvertToLocString(
            "Eng: Testing cannot be started because there is a procedure for connecting securities to the trading _" +
            "Ru: Тестирование не может быть начато, т.к. идёт процедура подключения бумаг в торги_");

        public string Message98 => OsLocalization.ConvertToLocString(
           "Eng:In incoming securities, missing Name_" +
           "Ru:Во входящих бумагах, отсутствуют Name_");

        public string Message99 => OsLocalization.ConvertToLocString(
            "Eng:Intercepted attempt to revoke an order when the connection is off!_" +
            "Ru:Перехвачена попытка отозвать ордер при выключенном соединении!_");

        public string Message100 => OsLocalization.ConvertToLocString(
            "Eng:Connector operating time_" +
            "Ru:Время работы коннектора_");

        public string Message101 => OsLocalization.ConvertToLocString(
            "Eng:. Connection closed by remote party. WebSocket disable_" +
            "Ru:. Соединение закрыто удаленной стороной. WebSocket отключен_");

        public string Message102 => OsLocalization.ConvertToLocString(
            "Eng:The program automatically went into reconnect mode. _" +
            "Ru:Программа автоматически перешла в режим повторного подключения. _");

        public string Message103 => OsLocalization.ConvertToLocString(
            "Eng:One of the sources does not have data connected. Do you want to continue? _" +
            "Ru:В одном из источников не подключены данные. Вы хотите продолжить? _");

        public string Message104 => OsLocalization.ConvertToLocString(
            "Eng:Connection during the non-trading period of the connector is interrupted_" +
            "Ru:Подключение в неторговый период коннектора прервано_");

        public string Message105 => OsLocalization.ConvertToLocString(
         "Eng:You are adding security # to the ignored list.\nIt will no longer be tracked in the portfolio, the virtual position will be deleted from the bot_" +
         "Ru:Вы добавляете инструмент # в список игнорируемых.\nОн больше не будет отслеживаться в портфеле, виртуальная позиция будет удалена из бота._");

        public string Message106 => OsLocalization.ConvertToLocString(
         "Eng:You are going to remove # security from the ignored list.The bot will start monitoring it in the portfolio and possibly create a viral position._" +
         "Ru:Вы собираетесь удалить инструмент # из игнорируемых.\nБот начнёт следить за ним в портфеле и, возможно, создаст вируальную позицию._");

        public string Message107 => OsLocalization.ConvertToLocString(
        "Eng: security was not found in the connector's securities. Perhaps this is the currency for transactions._" +
        "Ru: не найден в торгуемых у коннектора. Возможно это валюта для операций. Либо надо включить соответствующую площадку в настройках коннектора._");

        public string Message108 => OsLocalization.ConvertToLocString(
          "Eng: Add to the ignored list_" +
          "Ru: Добавьте в список игнорируемых_");

        public string Message109 => OsLocalization.ConvertToLocString(
          "Eng: Deletion is not possible_" +
          "Ru: Удаление невозможно_");

        public string Message111 => OsLocalization.ConvertToLocString(
          "Eng:There are no positions in the portfolio. Check the connection_" +
          "Ru:Нет позиций в портфеле. Проверьте подключение_");

        public string Message112 => OsLocalization.ConvertToLocString(
          "Eng:There are no papers in the connector. Check the connection_" +
          "Ru:В коннекторе нет бумаг. Проверьте подключение_");

        public string Message113 => OsLocalization.ConvertToLocString(
          "Eng:First, connect the bot to the portfolio to avoid deleting the quoted currency._" +
          "Ru:Сначала подключите бота к портфелю, чтобы избежать удаления котируемой валюты._");

        // Запись выдаёт TlsCertificateChainDiagnostics при ошибке цепочки TLS-сертификатов
        public string Message114 => OsLocalization.ConvertToLocString(
            "Eng:TLS certificate chain is not trusted. Russian Trusted Root CA or Russian Trusted Sub CA may be located in the Disallowed store. To fix, run certlm.msc, remove both Russian Trusted certificates from the Disallowed Certificates store, import the root certificate to Trusted Root Certification Authorities, import the sub CA certificate to Intermediate Certification Authorities and restart the terminal_" +
            "Ru:Цепочка TLS-сертификатов не доверена. Возможно, корни НУЦ Минцифры Russian Trusted Root CA или Russian Trusted Sub CA лежат в хранилище Недоверенные сертификаты. Для исправления запустите certlm.msc, удалите оба сертификата НУЦ из хранилища Недоверенные сертификаты, импортируйте корневой сертификат в Доверенные корневые центры сертификации, сертификат суб-ЦА в Промежуточные цепочки сертификации и перезапустите терминал_");

        public string TitleTester => OsLocalization.ConvertToLocString(
            "Eng:Exchange emulator_" +
            "Ru:Эмулятор биржи_");

        public string ButtonSetFolder => OsLocalization.ConvertToLocString(
            "Eng:Find in folder_" +
            "Ru:Указать в папке_");

        public string Button1 => OsLocalization.ConvertToLocString(
            "Eng:More settings_" +
            "Ru:Дополнительно_");

        public string Button2 => OsLocalization.ConvertToLocString(
            "Eng:Start test_" +
            "Ru:Начать тест_");

        public string ServerParam1 => OsLocalization.ConvertToLocString(
            "Eng:Keep trade history_" +
            "Ru:Сохранять историю трейдов_");

        public string ServerParam2 => OsLocalization.ConvertToLocString(
            "Eng:Days to load trades_" +
            "Ru:Трейдов подгружать, дней_");

        public string ServerParamPublicKey => OsLocalization.ConvertToLocString(
            "Eng:Public key_" +
            "Ru:Public key_");

        public string ServerParameterSecretKey => OsLocalization.ConvertToLocString(
            "Eng:Secret key_" +
            "Ru:Secret key_");

        public string ServerParameterPassphrase => OsLocalization.ConvertToLocString(
            "Eng:Passphrase_" +
            "Ru:Passphrase_");

        public string ServerParamToken => OsLocalization.ConvertToLocString(
            "Eng:Token_" +
            "Ru:Token_");

        public string ServerParamTokenDescription => OsLocalization.ConvertToLocString(
            "Eng:Access token for T-Invest API. Issued in the T-Invest personal account in the API section. Full access token is required for trading._" +
            "Ru:Токен доступа к API Т-Инвест. Выдаётся в личном кабинете Т-Инвест в разделе API. Для торговли нужен токен с полным доступом._");

        public string ServerParamBCSTokenDescription => OsLocalization.ConvertToLocString(
      "Eng:Access token for BCS API. It is issued in the personal account of the BCS broker in the account menu. You need a token for trading and reading data._" +
      "Ru:Токен доступа к API БКС. Выдаётся в личном кабинете брокера БКС в меню счета. Нужен токен для торговли и чтения данных._");

        public string Memo => OsLocalization.ConvertToLocString(
            "Eng:Memo_" +
            "Ru:Memo_");

        public string ServerParamSubscription => OsLocalization.ConvertToLocString(
            "Eng:Paid subscription_" +
            "Ru:Платная подписка_");

        public string ServerParamGrpcConnection => OsLocalization.ConvertToLocString(
           "Eng:Сonnection in router_" +
           "Ru:Подключение через роутер_");

        public string ServerParamId => OsLocalization.ConvertToLocString(
            "Eng:Id_" +
            "Ru:Id_");

        public string ServerParamProxy => OsLocalization.ConvertToLocString(
            "Eng:Proxy_" +
            "Ru:Прокси_");

        public string ServerParamLeverage => OsLocalization.ConvertToLocString(
            "Eng:Leverage_" +
            "Ru:Плечо_");

        public string ServerParam3 => OsLocalization.ConvertToLocString(
            "Eng:Load data type_" +
            "Ru:Скачиваем_");

        public string ServerParam4 => OsLocalization.ConvertToLocString(
            "Eng:Is margin trading_" +
            "Ru:Маржинальная торговля_");

        public string ServerParam5 => OsLocalization.ConvertToLocString(
            "Eng:Keep candle history_" +
            "Ru:Сохранять историю свечек_");

        public string ServerParam6 => OsLocalization.ConvertToLocString(
            "Eng:Candles to load_" +
            "Ru:Свечей подгружать_");

        public string ServerParam7 => OsLocalization.ConvertToLocString(
            "Eng:Bid Ask in trades_" +
            "Ru:Грузим данные bid/ask в трейды_");

        public string ServerParam8 => OsLocalization.ConvertToLocString(
            "Eng:Remove Trades From Memory_" +
            "Ru:Удалять трейды из памяти_");

        public string ServerParam9 => OsLocalization.ConvertToLocString(
            "Eng:Remove Candles From Memory_" +
            "Ru:Удалять свечи из памяти_");

        public string ServerParam10 => OsLocalization.ConvertToLocString(
           "Eng:Use Full Market Depth_" +
           "Ru:Использовать полный стакан_");

        public string ServerParam11 => OsLocalization.ConvertToLocString(
          "Eng:Skip trades with the same price_" +
          "Ru:Пропускать сделки с одинаковой ценой_");

        public string ServerParam12 => OsLocalization.ConvertToLocString(
          "Eng:View securities_" +
          "Ru:Просмотр бумаг_");

        public string ServerParam13 => OsLocalization.ConvertToLocString(
          "Eng:Market depth levels_" +
          "Ru:Уровней в стакане_");

        public string ServerParam14 => OsLocalization.ConvertToLocString(
          "Eng:Non trading periods_" +
          "Ru:Неторговые периоды_");

        public string UseStock => OsLocalization.ConvertToLocString(
            "Eng:Stock_" +
            "Ru:Акции_");

        public string UseFutures => OsLocalization.ConvertToLocString(
            "Eng:Futures_" +
            "Ru:Фьючерсы_");

        public string UseOptions => OsLocalization.ConvertToLocString(
            "Eng:Options_" +
            "Ru:Опционы_");

        public string UseBonds => OsLocalization.ConvertToLocString(
            "Eng:Bonds_" +
            "Ru:Облигации_");

        public string UseCurrency => OsLocalization.ConvertToLocString(
            "Eng:Currency_" +
            "Ru:Валюты_");

        public string UseMoexStock => OsLocalization.ConvertToLocString(
            "Eng:MOEX Stock_" +
            "Ru:MOEX Акции_");

        public string UseOtcStock => OsLocalization.ConvertToLocString(
            "Eng:OtcStock_" +
            "Ru:ОТС Акции_");

        public string UseFunds => OsLocalization.ConvertToLocString(
            "Eng:Funds_" +
            "Ru:Фонды_");

        public string UseOther => OsLocalization.ConvertToLocString(
            "Eng:Other_" +
            "Ru:Другое_");

        public string UseCreditMargin => OsLocalization.ConvertToLocString(
            "Eng:Use credit (margin)_" +
            "Ru:Использовать кредит (плечо)_");

        public string UseCreditMarginDescription => OsLocalization.ConvertToLocString(
            "Eng:Allow the use of broker credit (leverage) when placing orders. Applies to instruments for which the broker allows credit (opmask usecredit). Not applicable to FORTS._" +
            "Ru:Разрешить использование кредита брокера (плеча) при выставлении заявок. Действует для инструментов, по которым брокер разрешает кредит (opmask usecredit). Не применяется на FORTS._");

        public string UseStockDescription => OsLocalization.ConvertToLocString(
            "Eng:Load stocks into the securities list and allow trading them._" +
            "Ru:Загружать акции в список бумаг и разрешить торговлю ими._");

        public string UseFuturesDescription => OsLocalization.ConvertToLocString(
            "Eng:Load futures into the securities list and allow trading them._" +
            "Ru:Загружать фьючерсы в список бумаг и разрешить торговлю ими._");

        public string UseBondsDescription => OsLocalization.ConvertToLocString(
          "Eng:Load futures into the securities list and allow trading them._" +
          "Ru:Загружать облигации в список бумаг и разрешить торговлю ими._");

        public string UseCurrencyDescription => OsLocalization.ConvertToLocString(
           "Eng:Load futures into the securities list and allow trading them._" +
           "Ru:Загружать вылюты в список бумаг и разрешить торговлю ими._");

        public string UseFundsDescription => OsLocalization.ConvertToLocString(
           "Eng:Load futures into the securities list and allow trading them._" +
           "Ru:Загружать фонды в список бумаг и разрешить торговлю ими._");

        public string UseOptionsDescription => OsLocalization.ConvertToLocString(
            "Eng:Load options into the securities list and allow trading them. Currently options trading is not available via T-Invest API._" +
            "Ru:Загружать опционы в список бумаг и разрешить торговлю ими. В настоящее время торговля опционами через API Т-Инвест недоступна._");

        public string UseOtherDescription => OsLocalization.ConvertToLocString(
            "Eng:Load bonds, ETFs and indicative instruments into the securities list and allow trading them._" +
            "Ru:Загружать облигации, ETF и индикативные инструменты в список бумаг и разрешить торговлю ими._");

        public string UseOtherDescription2 => OsLocalization.ConvertToLocString(
          "Eng:Load others available  instruments into the securities list and allow trading them._" +
          "Ru:Загружать другие доступные инструменты в список бумаг и разрешить торговлю ими._");

        public string SetDepthLevelsDescription => OsLocalization.ConvertToLocString(
     "Eng:Set the number of Bid levels and Ask levels to be fed into depth._" +
     "Ru:Установка количества уровней Bid и уровней Ask, которые будут подаваться в стакан._");

        public string FullLogConnector => OsLocalization.ConvertToLocString(
            "Eng:Full logging of user's orders and trades_" +
            "Ru:Полное логирование ордеров и трейдов пользователя_");

        public string FullLogConnectorDescription => OsLocalization.ConvertToLocString(
            "Eng:Logs all connector events including every order and trade update_" +
            "Ru:Полное логирование всех событий коннектора включая все обновления ордеров и сделок_");

        public string ReconnectingAfterNoneOrder => OsLocalization.ConvertToLocString(
            "Eng:Reconnecting after a None order_" +
            "Ru:Переподключение после None ордера_");

        public string PortfolioOnlyBots => OsLocalization.ConvertToLocString(
            "Eng:Bot only portfolio_" +
            "Ru:Портфель только из роботов_");

        public string PortfolioSeparator => OsLocalization.ConvertToLocString(
            "Eng:Portfolio separator_" +
            "Ru:Разделитель портфеля_");

        public string UseSecInfoUpdates => OsLocalization.ConvertToLocString(
            "Eng:Use sec info updates_" +
            "Ru:Включить обновления инструментов_");

        public string ButtonNameChangePassword => OsLocalization.ConvertToLocString(
            "Eng:Change password_" +
            "Ru:Изменить пароль_");

        public string Exchange => OsLocalization.ConvertToLocString(
            "Eng:Exchange_" +
            "Ru:Биржа_"
        );
        public string IgnoreMorningAuctionTrades => OsLocalization.ConvertToLocString(
            "Eng:Ignore morning auction trades_" +
            "Ru:Игнорировать сделки утреннего аукциона_");

        public string IgnoreMorningAuctionTradesDescription => OsLocalization.ConvertToLocString(
            "Eng:When enabled, the connector discards morning auction trades arriving before the main session start. This protects from false signals on the gap from the previous close, but candles built from the trade feed will not match the broker terminal. Disabled by default._" +
            "Ru:Если включено, коннектор отбрасывает утренние аукционные сделки до начала основной торговой сессии. Это защищает от ложных сигналов на гэпе от предыдущего закрытия, но свечи по ленте сделок не совпадут с терминалом брокера. По умолчанию выключено._");

        public string FilterOutDealerData => OsLocalization.ConvertToLocString(
            "Eng:Filter out T-Invest dealer (OTC) data_" +
            "Ru:Отфильтровать дилерские (внебирж.) данные Т-Инвест_");

        public string FilterOutDealerDataDescription => OsLocalization.ConvertToLocString(
            "Eng:When enabled, the connector excludes data from T-Invest internal liquidity (dealer quotes and trades, including broker-initiated weekend trading). Candles, trade feed, order book and last prices come from the exchange only. MOEX-initiated weekend sessions are kept. Disable if you trade via T-Invest internal liquidity and need this data._" +
            "Ru:Если включено, коннектор отсекает данные внутренней ликвидности Т-Инвест (дилерские котировки и сделки, включая инициированные брокером торги выходного дня). Свечи, лента сделок, стакан и последние цены берутся только с биржи. Выходные сессии, инициированные MOEX, сохраняются. Выключите, если торгуете через внутреннюю ликвидность Т-Инвест и эти данные вам нужны._");

        public string AuthorizationCode => OsLocalization.ConvertToLocString(
            "Eng:Authorization code_" +
            "Ru:Код авторизации_");

        public string SendButton => OsLocalization.ConvertToLocString(
           "Eng:Send_" +
           "Ru:Отправить_");

        public string TelegramAuthTitle => OsLocalization.ConvertToLocString(
           "Eng:Telegram authorization_" +
           "Ru:Telegram авторизация_");

        public string ServerParamTelegramChannels => OsLocalization.ConvertToLocString(
           "Eng:Telegram channel IDs_" +
           "Ru:ID каналов Telegram_");

        public string ServerParamTelegramChannelsDescription => OsLocalization.ConvertToLocString(
           "Eng:Comma separated channel IDs. Channel ID starts with -100, group ID starts with minus. Example. -1001234567890, -123456789_" +
           "Ru:ID каналов через запятую. ID канала начинается с -100, ID группы с минуса. Пример. -1001234567890, -123456789_");

        public string ServerParamTelegramApiId => OsLocalization.ConvertToLocString(
           "Eng:API ID_" +
           "Ru:API ID_");

        public string ServerParamTelegramApiIdDescription => OsLocalization.ConvertToLocString(
           "Eng:API ID of your Telegram application. Get it at my.telegram.org_" +
           "Ru:API ID вашего приложения Telegram. Получить на my.telegram.org_");

        public string ServerParamTelegramApiHash => OsLocalization.ConvertToLocString(
           "Eng:API Hash_" +
           "Ru:API Hash_");

        public string ServerParamTelegramApiHashDescription => OsLocalization.ConvertToLocString(
           "Eng:API Hash of your Telegram application. Get it at my.telegram.org_" +
           "Ru:API Hash вашего приложения Telegram. Получить на my.telegram.org_");

        public string ServerParamTelegramPhone => OsLocalization.ConvertToLocString(
           "Eng:Phone number_" +
           "Ru:Номер телефона_");

        public string ServerParamTelegramPhoneDescription => OsLocalization.ConvertToLocString(
           "Eng:Phone number of the Telegram account in international format_" +
           "Ru:Номер телефона аккаунта Telegram в международном формате_");

        public string ServerParamTelegramMaxMissedNewsAge => OsLocalization.ConvertToLocString(
           "Eng:Max missed news age, hours (0 = all)_" +
           "Ru:Макс. возраст пропущенных новостей, часов (0 = все)_");

        public string ServerParamTelegramMaxMissedNewsAgeDescription => OsLocalization.ConvertToLocString(
           "Eng:News older than this number of hours are not sent to robots after reconnect. Zero disables the filter_" +
           "Ru:Новости старше указанного количества часов не отправляются роботам после переподключения. Ноль отключает фильтр_");

        public string LeverageButton => OsLocalization.ConvertToLocString(
           "Eng:Set leverage_" +
           "Ru:Настроить обеспечение_");

        public string LeverageButtonCommit => OsLocalization.ConvertToLocString(
           "Eng:The button opens the leverage settings window for instruments._" +
           "Ru:Кнопка открывает окно настроек плеча по инструментам._");

        public string LabelIgnorSec => OsLocalization.ConvertToLocString(
         "Eng: Ignored securities _" +
         "Ru: Игнорируемые инструменты _");

        public string Label325 => OsLocalization.ConvertToLocString(
         "Eng:Synchronization_" +
         "Ru:Синхронизация_");

        public string Label326 => OsLocalization.ConvertToLocString(
         "Eng:Instrument_" +
         "Ru:Инструмент_");

        public string Label327 => OsLocalization.ConvertToLocString(
         "Eng:Copy journal_" +
         "Ru:Копи-журнал_");

        public string Label328 => OsLocalization.ConvertToLocString(
         "Eng:Slave portfolio_" +
         "Ru:Ведомый портфель_");

        public string Label329 => OsLocalization.ConvertToLocString(
         "Eng:Difference_" +
         "Ru:Разница_");

        public string Label330 => OsLocalization.ConvertToLocString(
         "Eng:Synchronize_" +
         "Ru:Синхронизировать_");

        public string Label331 => OsLocalization.ConvertToLocString(
         "Eng:Position synchronization aligns the volume of the instrument between the copy journal and the real slave portfolio. If the difference is non-zero, click the Sync button in the row - a market order for the difference will be sent._" +
         "Ru:Синхронизация позиций выравнивает объём по инструменту между копи-журналом и реальным ведомым портфелем. Если разница не нулевая, нажмите кнопку Sync в строке — будет отправлен рыночный ордер на разницу._");

        public string Label332 => OsLocalization.ConvertToLocString(
         "Eng:Dividends_" +
         "Ru:Дивиденды_");

        public string Label333 => OsLocalization.ConvertToLocString(
         "Eng:Security_" +
         "Ru:Бумага_");

        public string Label334 => OsLocalization.ConvertToLocString(
         "Eng:Date_" +
         "Ru:Дата_");

        public string Label335 => OsLocalization.ConvertToLocString(
         "Eng:Sum_" +
         "Ru:Сумма_");

        public string Label336 => OsLocalization.ConvertToLocString(
         "Eng:Bot_" +
         "Ru:Робот_");

        public string Label337 => OsLocalization.ConvertToLocString(
         "Eng:Open data base_" +
         "Ru:Открыть базу данных_");

        public string Label338 => OsLocalization.ConvertToLocString(
         "Eng:Update data base_" +
         "Ru:Обновить базу данных_");

        public string Label339 => OsLocalization.ConvertToLocString(
         "Eng:Updating dividend data can take 5 minutes or more and requires a stable internet connection. Continue?_" +
         "Ru:Обновление данных по дивидендам может занять 5 и более минут и требует стабильного интернета. Продолжить?_");

        public string Label340 => OsLocalization.ConvertToLocString(
         "Eng:Updating dividend data. Please wait..._" +
         "Ru:Обновление данных по дивидендам. Пожалуйста, подождите..._");

        public string LabelPaymentDate => OsLocalization.ConvertToLocString(
         "Eng:Payment date_" +
         "Ru:Дата выплаты_");

        public string LabelTabItemDividends => OsLocalization.ConvertToLocString(
         "Eng: Dividends _" +
         "Ru: Дивиденды _");

        public string LabelDividendsIsOn => OsLocalization.ConvertToLocString(
         "Eng:Is On_" +
         "Ru:Включено_");

        public string LabelAccrualsAndCharges => OsLocalization.ConvertToLocString(
         "Eng:Accruals & Charges_" +
         "Ru:Начисления и списания_");

        public string LabelTabItemMargin => OsLocalization.ConvertToLocString(
         "Eng: Margin _" +
         "Ru: Маржа _");

        public string LabelTabItemTaxes => OsLocalization.ConvertToLocString(
         "Eng: Taxes _" +
         "Ru: Налоги _");

        public string LabelTabItemFunding => OsLocalization.ConvertToLocString(
         "Eng: Funding _" +
         "Ru: Фандинг _");

        public string LabelFundingTimeZone => OsLocalization.ConvertToLocString(
         "Eng:Time zone_" +
         "Ru:Таймзона_");

        public string LabelFundingOpenBase => OsLocalization.ConvertToLocString(
         "Eng:Open base_" +
         "Ru:Открыть базу_");

        public string LabelFundingDownload => OsLocalization.ConvertToLocString(
         "Eng:Download_" +
         "Ru:Скачать_");

        public string LabelFundingSecurities => OsLocalization.ConvertToLocString(
         "Eng:securities_" +
         "Ru:инструментов_");

        public string LabelMarginRegime => OsLocalization.ConvertToLocString(
         "Eng:Regime_" +
         "Ru:Режим_");

        public string LabelChargeDate => OsLocalization.ConvertToLocString(
         "Eng:Charge date_" +
         "Ru:Дата списания_");

        public string LabelComment => OsLocalization.ConvertToLocString(
         "Eng:Comment_" +
         "Ru:Комментарий_");

        public string LabelHelpDividends => OsLocalization.ConvertToLocString(
         "Eng:Dividends are credited to positions held open on the T-1 date, the last day to receive the payment. Money is credited to the virtual portfolio with a delay of 7 calendar days, net of 13 percent income tax. A synthetic position with the divs suffix is added to the robot journal._" +
         "Ru:Дивиденды начисляются на позиции, открытые на дату Т-1 — последний день для получения выплаты. Деньги зачисляются на виртуальный портфель с задержкой 7 календарных дней за вычетом налога 13 процентов. В журнал робота добавляется синтетическая позиция с суффиксом divs._");

        public string LabelHelpMargin => OsLocalization.ConvertToLocString(
         "Eng:A margin fee is charged daily for borrowed funds. The loan is the full volume of short positions plus the long volume exceeding the deposit. Futures are counted with a coefficient of 0.2 in both directions. Rates are set in the tables. Summ mode is a tiered daily fee, Percent mode is an annual rate._" +
         "Ru:Маржинальная плата списывается ежедневно за заёмные средства. Заём — это весь объём шортов плюс объём лонгов сверх депозита. Фьючерсы учитываются с коэффициентом 0.2 в обоих направлениях. Тарифы задаются в таблицах. Режим Summ — ступенчатая плата в день, Percent — годовая ставка._");

        public string LabelHelpTaxes => OsLocalization.ConvertToLocString(
         "Eng:Once a year a tax is charged on the profit of closed positions. Dividend payments and tax positions are excluded from the base, margin fees reduce it. The rate is set for each year in the table. Commodity futures are taxed separately._" +
         "Ru:Раз в год списывается налог с прибыли закрытых позиций. Дивидендные выплаты и позиции налога исключаются из базы, расходы на маржу её уменьшают. Ставка задаётся для каждого года в таблице. Товарные фьючерсы облагаются отдельно._");

        public string LabelAcceptRemoveClearing => OsLocalization.ConvertToLocString(
         "Eng:Are you sure you want to remove the clearing?_" +
         "Ru:Вы уверены, что хотите удалить время отзыва ордеров?_");

        public string LabelAcceptRemoveNonTradePeriod => OsLocalization.ConvertToLocString(
         "Eng:Are you sure you want to remove the non trade period?_" +
         "Ru:Вы уверены, что хотите удалить неторговый период?_");

        public string Label341 => OsLocalization.ConvertToLocString(
         "Eng:Encryption_" +
         "Ru:Шифрование_");

        public string Label342 => OsLocalization.ConvertToLocString(
         "Eng:Server passwords encryption_" +
         "Ru:Шифрование паролей серверов_");

        public string Label343 => OsLocalization.ConvertToLocString(
         "Eng:Do you want to encrypt server passwords (API keys) stored on this computer?_" +
         "Ru:Зашифровать пароли серверов (ключи API), хранящиеся на этом компьютере?_");

        public string Label344 => OsLocalization.ConvertToLocString(
         "Eng:Current password_" +
         "Ru:Текущий пароль_");

        public string Label345 => OsLocalization.ConvertToLocString(
         "Eng:New password_" +
         "Ru:Новый пароль_");

        public string Label346 => OsLocalization.ConvertToLocString(
         "Eng:Repeat password_" +
         "Ru:Повторите пароль_");

        public string Label347 => OsLocalization.ConvertToLocString(
         "Eng:Enable_" +
         "Ru:Включить_");

        public string Label348 => OsLocalization.ConvertToLocString(
         "Eng:Disable_" +
         "Ru:Выключить_");

        public string Label349 => OsLocalization.ConvertToLocString(
         "Eng:Change password_" +
         "Ru:Сменить пароль_");

        public string Label350 => OsLocalization.ConvertToLocString(
         "Eng:Wrong password. Try again_" +
         "Ru:Неверный пароль. Попробуйте ещё_");

        public string Label351 => OsLocalization.ConvertToLocString(
         "Eng:Password must be at least 8 characters_" +
         "Ru:Пароль должен быть не короче 8 символов_");

        public string Label352 => OsLocalization.ConvertToLocString(
         "Eng:Passwords do not match_" +
         "Ru:Пароли не совпадают_");

        public string Label353 => OsLocalization.ConvertToLocString(
         "Eng:Status_" +
         "Ru:Статус_");

        public string Label354 => OsLocalization.ConvertToLocString(
         "Eng:Encryption is on_" +
         "Ru:Шифрование включено_");

        public string Label355 => OsLocalization.ConvertToLocString(
         "Eng:Encryption is off_" +
         "Ru:Шифрование выключено_");

        public string Label356 => OsLocalization.ConvertToLocString(
         "Eng:Unlock_" +
         "Ru:Разблокировать_");

        public string Label357 => OsLocalization.ConvertToLocString(
         "Eng:Close_" +
         "Ru:Закрыть_");

        public string Label358 => OsLocalization.ConvertToLocString(
         "Eng:Passwords are encrypted. Enter the master password to unlock_" +
         "Ru:Пароли зашифрованы. Введите мастер-пароль для разблокировки_");

        public string Label362 => OsLocalization.ConvertToLocString(
         "Eng:Forgotten password cannot be recovered. API keys must be re-entered_" +
         "Ru:Забытый пароль восстановить невозможно. Ключи API придётся ввести заново_");

        public string Label363 => OsLocalization.ConvertToLocString(
         "Eng:Cancel_" +
         "Ru:Отмена_");

        public string Label364 => OsLocalization.ConvertToLocString(
         "Eng: Setup _" +
         "Ru: Установка _");

        public string Label365 => OsLocalization.ConvertToLocString(
         "Eng: Unlock _" +
         "Ru: Разблокировка _");

        public string Label366 => OsLocalization.ConvertToLocString(
         "Eng: Change _" +
         "Ru: Смена _");

        public string Label367 => OsLocalization.ConvertToLocString(
         "Eng: Disable _" +
         "Ru: Отключение _");

        public string Label368 => OsLocalization.ConvertToLocString(
         "Eng:Encryption will be disabled. All keys will be decrypted to plain text_" +
         "Ru:Шифрование будет выключено. Все ключи расшифруются в открытый вид_");

        public string Label369 => OsLocalization.ConvertToLocString(
         "Eng:Operation failed. See the log for details_" +
         "Ru:Операция не выполнена. Подробности в логе_");

        public string Label370 => OsLocalization.ConvertToLocString(
         "Eng:Here you can enable encryption of server passwords (API keys) stored on this computer.\n\nCreate a master password of at least 8 characters. All keys of all connectors will be encrypted with it. After the program starts, you will need to enter the master password once - all connectors will be decrypted for the session.\n\nThe master password is not stored anywhere and cannot be recovered. If you forget it, you will have to re-enter all API keys manually._" +
         "Ru:Здесь включается шифрование паролей серверов (ключей API), хранящихся на этом компьютере.\n\nПридумайте мастер-пароль не короче 8 символов. Все ключи всех коннекторов будут зашифрованы им. После запуска программы мастер-пароль нужно будет ввести один раз - все коннекторы расшифруются на время сессии.\n\nМастер-пароль нигде не хранится и не восстанавливается. Если Вы его забудете, все ключи API придётся ввести заново вручную_");

        public string Label371 => OsLocalization.ConvertToLocString(
         "Eng:Server passwords on this computer are encrypted. Enter the master password you created when enabling encryption.\n\nAfter a successful entry, all connectors will be decrypted until the program is closed. You will not need to enter the password again in this session.\n\nIf the password is wrong, nothing will happen - you can try again. If you close the window without entering the password, encrypted connectors will not receive their keys and will not connect._" +
         "Ru:Пароли серверов на этом компьютере зашифрованы. Введите мастер-пароль, который Вы создавали при включении шифрования.\n\nПосле успешного ввода все коннекторы расшифруются до закрытия программы. Повторно вводить пароль в этой сессии не потребуется.\n\nЕсли пароль неверный, ничего страшного - попробуйте ещё. Если закрыть окно без ввода, зашифрованные коннекторы не получат свои ключи и не подключатся_");

        public string Label372 => OsLocalization.ConvertToLocString(
         "Eng:Here you can change the master password that encrypts server passwords.\n\nEnter the current master password and the new one twice. All keys of all connectors will be decrypted with the old password and immediately re-encrypted with the new one. The operation is safe - if anything goes wrong, the files will remain encrypted with the old password._" +
         "Ru:Здесь меняется мастер-пароль, которым зашифрованы пароли серверов.\n\nВведите текущий мастер-пароль и дважды новый. Все ключи всех коннекторов будут расшифрованы старым паролем и сразу зашифрованы новым. Операция безопасна - если что-то пойдёт не так, файлы останутся зашифрованы старым паролем_");

        public string Label373 => OsLocalization.ConvertToLocString(
         "Eng:Here you can completely disable encryption of server passwords.\n\nEnter the current master password. All keys of all connectors will be decrypted and stored in plain text, as before encryption was enabled. The master password will be forgotten by the program.\n\nThis operation is available only locally in this window. It cannot be performed through the API._" +
         "Ru:Здесь можно полностью выключить шифрование паролей серверов.\n\nВведите текущий мастер-пароль. Все ключи всех коннекторов будут расшифрованы и сохранены в открытом виде, как до включения шифрования. Мастер-пароль будет забыт программой.\n\nЭта операция доступна только локально в этом окне. Через API её выполнить нельзя_");

        public string Label374 => OsLocalization.ConvertToLocString(
         "Eng:Number of order book levels to subscribe. books5 - 5 levels, books50 - 50 levels. If the standard parameter \"Use full market depth\" is set to False, books1 (best bid/ask) is used regardless of this setting_" +
         "Ru:Количество уровней в стакане при подписке. books5 - 5 уровней, books50 - 50 уровней. Если стандартный параметр \"Использовать полный стакан\" выключен (False), то используется books1 (лучший бид/аск) независимо от этой настройки_");

        public string Label375 => OsLocalization.ConvertToLocString(
        "Eng:Number of order book levels. 5 - 5 levels updated every 100 ms (low load). 400 - up to 400 levels with incremental updates on every change (high CPU load)_" +
        "Ru:Количество уровней стакана. 5 - 5 уровней с обновлением раз в 100 мс (низкая нагрузка). 400 - до 400 уровней с инкрементальными обновлениями на каждое изменение (высокая нагрузка на ЦП)_");

        public string Label376 => OsLocalization.ConvertToLocString(
         "Eng:Test period is not set. Set the start and end dates of the test period in Tester settings._" +
         "Ru:Период тестирования не задан. Укажите даты начала и окончания периода тестирования в настройках Тестера._");

        public string Label377 => OsLocalization.ConvertToLocString(
         "Eng:Test period was corrected to the data available. Available period from {0} to {1}_" +
         "Ru:Период тестирования скорректирован по имеющимся данным. Доступный период с {0} по {1}_");
    }
}

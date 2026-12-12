surgery-ui-window-title = Операция
surgery-ui-window-parts = < Части
surgery-ui-window-surgeries = < Операции
surgery-ui-window-steps = < Этапы
surgery-ui-window-steps-error-skills = У вас нет хирургических навыков.
surgery-ui-window-steps-error-table = Для этого нужен операционный стол.
surgery-ui-window-steps-error-armor = Необходимо снять обмундирование!
surgery-ui-window-steps-error-tools = Отсутствуют инструменты.
surgery-error-laying = Пациент должен лежать!
surgery-error-self-surgery = Вы не можете оперировать себя!
surgery-part-damage-evaded = { $user } едва увернулся!

surgery-verb-text = Начать операцию
surgery-verb-message = Начать операцию на этой цели.

# Arcane-Start
surgery-ui-window-step-required-tool = Для этого этапа требуется { $tool }.
surgery-condition-no-treatable-wounds-self = У вас нет ран, подходящих для этой процедуры.
surgery-condition-no-treatable-wounds-target = У пациента нет ран, подходящих для этой процедуры.
surgery-condition-part-detached = Часть тела должна быть соединена с телом.
surgery-condition-no-part = Не выбрана часть тела для операции.
surgery-condition-trauma-present-self = Ваша травма препятствует этой операции ({ $trauma }).
surgery-condition-trauma-present-target = Травма пациента препятствует этой операции ({ $trauma }).
surgery-condition-trauma-missing-self = У вас нет травмы, для которой предназначена эта операция ({ $trauma }).
surgery-condition-trauma-missing-target = У пациента нет травмы, для которой предназначена эта операция ({ $trauma }).
surgery-condition-trauma-kind =
    { $kind ->
        [BoneDamage] повреждение костей
        [OrganDamage] повреждение органов
        [VeinsDamage] повреждение сосудов
        [NerveDamage] повреждение нервов
        [Dismemberment] отделение части тела
       *[other] травма
    }
surgery-condition-no-bleeding-self = У вас нет кровотечения.
surgery-condition-no-bleeding-target = У пациента нет кровотечения.
surgery-condition-stop-bleeding-self = Сначала остановите своё кровотечение.
surgery-condition-stop-bleeding-target = Сначала остановите кровотечение у пациента.
surgery-tool-scalpel = скальпель
surgery-tool-bone-saw = костная пила
surgery-tool-bone-gel = костный гель
surgery-tool-bone-setter = инструмент для вправления костей
surgery-tool-retractor = ретрактор
surgery-tool-hemostat = кровоостанавливающий зажим
surgery-tool-cautery = каутер
surgery-tool-drill = дрель
surgery-tool-tweezers = пинцет
surgery-tool-stitches = шовный материал
surgery-tool-wound-tender = средство для обработки ран
# Arcane-End

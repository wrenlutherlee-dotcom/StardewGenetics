<frame layout="96%[600..1560] 90%[340..920]"
       padding="12"
       background={@Mods/StardewUI/Sprites/ControlBorder}>
    <lane orientation="vertical" layout="stretch stretch" horizontal-content-alignment="middle">
        <banner background={@Mods/StardewUI/Sprites/BannerBackground}
                background-border-thickness="48, 0"
                padding="12"
                text={Title} />
        <label margin="0, 6, 0, 0" color="#4a2c10" text={Subtitle} horizontal-alignment="middle" />
        <frame *if={ShowReadOnlyNotice}
               layout="100% content"
               margin="0, 4, 0, 0"
               padding="6"
               background={@Mods/StardewUI/Sprites/ControlBorder}>
            <label color="#8a3b1a" layout="100% content" text={ReadOnlyReason} />
        </frame>
        <lane orientation="horizontal" layout="stretch stretch" margin="0, 8, 0, 0">
            <lane orientation="vertical" layout="29%[180..310] stretch" margin="0, 0, 8, 0">
                <lane orientation="horizontal" vertical-content-alignment="middle" layout="100% content" margin="0, 0, 0, 4">
                    <image sprite={@Mods/StardewGenetics.Base/Sprites/carriers:2} layout="26px 26px" margin="0, 0, 6, 0" />
                    <label font="dialogue" color="#4a2c10" layout="stretch content" text={MaterialHeader} />
                </lane>
                <label *if={IsMaterialListEmpty} color="#5a3a1a" layout="100% content" text={MaterialListEmptyText} />
                <scrollable layout="stretch stretch" peeking="128" scrollbar-margin="-48, 0, 0, 0">
                    <lane orientation="vertical" layout="stretch content" padding="0, 0, 48, 0">
                        <frame *repeat={Materials}
                               layout="100% content"
                               margin="0, 0, 0, 4"
                               padding="6"
                               background={@Mods/StardewUI/Sprites/ControlBorder}
                               opacity={Opacity}>
                            <lane orientation="vertical" layout="100% content">
                                <label color="#4a2c10" layout="100% content" text={DisplayLine} />
                                <label color="#6b3f19" scale="0.76" layout="100% content" text={SummaryLine} />
                                <label *if={HasRoleLabel} color="#8a3b1a" scale="0.82" layout="100% content" text={RoleLabel} />
                                <label color="#8a3b1a" layout="100% content" text={DisplayPrefix} />
                                <button layout="100% content"
                                        margin="2, 0, 0, 0"
                                        padding="6, 2"
                                        text={SelectLabel}
                                        click=|^SelectMaterial(this)| />
                                <button *if={ShowPartnerButton}
                                        layout="100% content"
                                        margin="0, 2, 0, 0"
                                        padding="6, 2"
                                        text={PartnerButtonLabel}
                                        click=|^SelectPartnerMaterial(this)| />
                            </lane>
                        </frame>
                    </lane>
                </scrollable>
            </lane>
            <lane orientation="vertical" layout="39%[240..470] stretch" margin="0, 0, 8, 0">
                <label font="dialogue" color="#4a2c10" layout="100% content" text={ActiveOperationName} />
                <label color="#5a3a1a" scale="0.78" layout="100% content" text={ActiveOperationHint} />
                <frame *if={ShowLockedNotice}
                       layout="100% content"
                       margin="0, 4, 0, 0"
                       padding="6"
                       background={@Mods/StardewUI/Sprites/ControlBorder}>
                    <label color="#8a3b1a" layout="100% content" text={LockedNoticeText} />
                </frame>
                <scrollable layout="stretch stretch" peeking="128" scrollbar-margin="-48, 0, 0, 0">
                    <lane orientation="vertical" layout="stretch content" padding="0, 0, 48, 0">
                        <label color="#6b3f19" scale="0.8" margin="0, 6, 0, 2" layout="100% content" text={OperationHeader} />
                        <button *repeat={Operations}
                                layout="100% content"
                                margin="0, 0, 0, 2"
                                padding="8, 3"
                                text={DisplayName}
                                opacity={Opacity}
                                tooltip={Hint}
                                click=|^SelectOperation(this)| />
                        <label color="#6b3f19" scale="0.8" margin="0, 6, 0, 2" layout="100% content" text={SourceSelectionText} />
                        <label *if={ShowSecondSelection} color="#6b3f19" scale="0.8" margin="0, 0, 0, 2" layout="100% content" text={SecondSelectionText} />
                        <frame *if={ShowSecondMaterialNotice}
                               layout="100% content"
                               margin="0, 2, 0, 2"
                               padding="6"
                               background={@Mods/StardewUI/Sprites/ControlBorder}>
                            <label color="#8a3b1a" scale="0.78" layout="100% content" text={SecondMaterialNotice} />
                        </frame>
                        <label *if={ShowParameterPickerHeader} color="#6b3f19" scale="0.8" margin="0, 6, 0, 2" layout="100% content" text={ParameterPickerHeader} />
                        <frame *if={ShowChromosomeChoices} layout="100% content" padding="6" background={@Mods/StardewUI/Sprites/ControlBorder}>
                            <lane orientation="vertical" layout="100% content">
                                <button *repeat={ChromosomeChoices}
                                        layout="100% content"
                                        margin="0, 0, 0, 2"
                                        padding="6, 2"
                                        text={DisplayLine}
                                        opacity={Opacity}
                                        tooltip={SelectLabel}
                                        click=|^SelectChromosome(this)| />
                            </lane>
                        </frame>
                        <label *if={ShowDonorChromosomeChoices} color="#6b3f19" scale="0.8" margin="0, 4, 0, 2" layout="100% content" text={DonorChromosomeHeader} />
                        <frame *if={ShowDonorChromosomeChoices} layout="100% content" padding="6" background={@Mods/StardewUI/Sprites/ControlBorder}>
                            <lane orientation="vertical" layout="100% content">
                                <button *repeat={DonorChromosomeChoices}
                                        layout="100% content"
                                        margin="0, 0, 0, 2"
                                        padding="6, 2"
                                        text={DisplayLine}
                                        opacity={Opacity}
                                        tooltip={SelectLabel}
                                        click=|^SelectChromosome(this)| />
                            </lane>
                        </frame>
                        <label *if={ShowTargetLocusChoices} color="#6b3f19" scale="0.8" margin="0, 4, 0, 2" layout="100% content" text={TargetLocusHeader} />
                        <frame *if={ShowTargetLocusChoices} layout="100% content" padding="6" background={@Mods/StardewUI/Sprites/ControlBorder}>
                            <lane orientation="vertical" layout="100% content">
                                <button *repeat={TargetLocusChoices}
                                        layout="100% content"
                                        margin="0, 0, 0, 2"
                                        padding="6, 2"
                                        text={DisplayLine}
                                        opacity={Opacity}
                                        tooltip={SelectLabel}
                                        click=|^SelectTargetLocus(this)| />
                            </lane>
                        </frame>
                        <label *if={ShowDonorLocusChoices} color="#6b3f19" scale="0.8" margin="0, 4, 0, 2" layout="100% content" text={DonorLocusHeader} />
                        <frame *if={ShowDonorLocusChoices} layout="100% content" padding="6" background={@Mods/StardewUI/Sprites/ControlBorder}>
                            <lane orientation="vertical" layout="100% content">
                                <button *repeat={DonorLocusChoices}
                                        layout="100% content"
                                        margin="0, 0, 0, 2"
                                        padding="6, 2"
                                        text={DisplayLine}
                                        opacity={Opacity}
                                        tooltip={SelectLabel}
                                        click=|^SelectDonorLocus(this)| />
                            </lane>
                        </frame>
                        <label *if={ShowChoiceEmpty} color="#5a3a1a" scale="0.8" layout="100% content" text={ChoiceEmptyText} />
                        <label color="#6b3f19" scale="0.8" margin="0, 6, 0, 2" layout="100% content" text={SelectionSummaryText} />
                        <label *if={ShowDonorAuthorization} color="#6b3f19" scale="0.8" layout="100% content" text={DonorAuthorizationText} />
                        <label *if={HasSourceStructure} color="#4a2c10" layout="100% content" margin="0, 6, 0, 2" text={SourceStructureHeader} />
                        <frame *if={HasSourceStructure} layout="100% content" padding="6" margin="0, 0, 0, 4" background={@Mods/StardewUI/Sprites/ControlBorder}>
                            <label color="#4a2c10" scale="0.84" layout="100% content" text={SourceStructureText} />
                        </frame>
                        <label *if={HasSecondStructure} color="#4a2c10" layout="100% content" margin="0, 4, 0, 2" text={SecondStructureHeader} />
                        <frame *if={HasSecondStructure} layout="100% content" padding="6" margin="0, 0, 0, 4" background={@Mods/StardewUI/Sprites/ControlBorder}>
                            <label color="#4a2c10" scale="0.84" layout="100% content" text={SecondStructureText} />
                        </frame>
                    </lane>
                </scrollable>
            </lane>
            <lane orientation="vertical" layout="32%[200..380] stretch">
                <label font="dialogue" color="#4a2c10" layout="100% content" text={PreviewHeader} />
                <label *if={ShowExecutionNotice} color="#6b3f19" layout="100% content" text={ExecutionNotice} />
                <frame layout="100% content" padding="6" margin="0, 4, 0, 4" background={@Mods/StardewUI/Sprites/ControlBorder}>
                    <label *if={ShowPreview} color="#4a2c10" layout="100% content" text={PreviewText} />
                </frame>
                <label color="#6b3f19" scale="0.8" layout="100% content" text={FooterHint} />
                <button layout="100% content"
                        margin="0, 4, 0, 3"
                        padding="10, 4"
                        text={PreviewLabel}
                        opacity={PreviewOpacity}
                        click=|^Preview()| />
                <button layout="100% content"
                        margin="0, 0, 0, 4"
                        padding="10, 4"
                        text={ExecuteLabel}
                        opacity={ExecuteOpacity}
                        click=|^Execute()| />
                <label font="dialogue" color="#4a2c10" layout="100% content" text={StatusHeader} />
                <label *if={HasStatus} color="#5a3a1a" layout="100% content" text={StatusText} />
                <label *if={HasResult} color="#4a2c10" layout="100% content" text={ResultText} />
            </lane>
        </lane>
    </lane>
</frame>

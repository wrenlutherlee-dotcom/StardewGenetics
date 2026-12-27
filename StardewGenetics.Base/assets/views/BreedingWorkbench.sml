<frame layout="96%[560..1400] 88%[300..900]"
       padding="14"
       background={@Mods/StardewUI/Sprites/ControlBorder}>
    <lane orientation="vertical" layout="stretch stretch" horizontal-content-alignment="middle">
        <banner background={@Mods/StardewUI/Sprites/BannerBackground}
                background-border-thickness="48, 0"
                padding="12"
                text={Title} />
        <label margin="0, 6, 0, 0"
               color="#4a2c10"
               text={Subtitle}
               horizontal-alignment="middle" />
        <lane orientation="horizontal" layout="stretch stretch" margin="0, 10, 0, 0">
            <lane orientation="vertical" layout="22%[170..218] stretch" margin="0, 0, 10, 0">
                <scrollable layout="stretch stretch" peeking="64" scrollbar-margin="-48, 0, 0, 0">
                    <lane orientation="vertical" layout="stretch content" padding="0, 0, 48, 0">
                        <lane orientation="horizontal" vertical-content-alignment="middle" layout="100% content" margin="0, 0, 0, 4">
                            <image sprite={@Mods/StardewGenetics.Base/Sprites/breeding:flask} layout="28px 28px" margin="0, 0, 6, 0" />
                            <label font="dialogue" color="#4a2c10" layout="stretch content" text={PageHeader} />
                        </lane>
                        <lane *repeat={Pages} orientation="vertical" layout="100% content">
                            <button *if={Unlocked}
                                    layout="100% content"
                                    margin="0, 0, 0, 3"
                                    padding="8, 4"
                                    text={DisplayName}
                                    opacity={Opacity}
                                    tooltip={Tooltip}
                                    click=|^SelectPage(this)| />
                            <frame *if={Locked}
                                   layout="100% content"
                                   margin="0, 0, 0, 3"
                                   padding="8, 4"
                                   opacity={Opacity}
                                   tooltip={Tooltip}
                                   background={@Mods/StardewUI/Sprites/ControlBorder}>
                                <label color="#5a3a1a" layout="stretch content" text={DisplayName} />
                            </frame>
                        </lane>
                        <lane orientation="horizontal" vertical-content-alignment="middle" layout="100% content" margin="0, 4, 0, 2">
                            <button layout="content content" padding="6, 2" text={PreviousPageLabel} click=|^PreviousPage()| />
                            <button layout="content content" margin="4, 0, 0, 0" padding="6, 2" text={NextPageLabel} click=|^NextPage()| />
                        </lane>
                        <label color="#5a3a1a" scale="0.8" layout="100% content" margin="0, 0, 0, 4" text={PageInfo} />
                        <label color="#5a3a1a" scale="0.78" layout="100% content" text={PageDescription} />
                        <frame *if={ShowLockedNotice}
                               layout="100% content"
                               margin="0, 0, 0, 4"
                               padding="6"
                               background={@Mods/StardewUI/Sprites/ControlBorder}>
                            <label color="#8a3b1a" scale="0.78" layout="100% content" text={LockedNoticeText} />
                        </frame>
                        <button layout="100% content"
                                margin="0, 6, 0, 4"
                                padding="8, 4"
                                text={GeneBankEntryLabel}
                                click=|^OpenGeneBank()| />
                        <frame *if={IsReadOnly}
                               layout="100% content"
                               padding="6"
                               background={@Mods/StardewUI/Sprites/ControlBorder}>
                            <lane orientation="vertical" layout="100% content">
                                <label font="dialogue" color="#8a3b1a" layout="100% content" text={ReadOnlyHeader} />
                                <label color="#7a4a21" scale="0.78" layout="100% content" text={ReadOnlyReason} />
                            </lane>
                        </frame>
                        <label font="dialogue" color="#4a2c10" margin="0, 6, 0, 2" layout="100% content" text={OperationHeader} />
                        <label *if={HasStatusLabel} color="#5a3a1a" scale="0.78" layout="100% content" text={StatusLabel} />
                        <label *if={HasLastError} color="#9a2a1a" scale="0.78" layout="100% content" text={LastErrorLabel} />
                        <label *if={HasLastActionLabel} color="#7a4a21" scale="0.75" layout="100% content" text={LastActionLabel} />
                    </lane>
                </scrollable>
            </lane>
            <lane orientation="vertical" layout="34%[190..300] stretch" margin="0, 0, 10, 0">
                <lane orientation="horizontal" vertical-content-alignment="middle" layout="100% content" margin="0, 0, 0, 4">
                    <image sprite={@Mods/StardewGenetics.Base/Sprites/breeding:seed} layout="28px 28px" margin="0, 0, 6, 0" />
                    <label font="dialogue" color="#4a2c10" layout="stretch content" text={InventoryHeader} />
                </lane>
                <frame layout="100% content"
                       padding="8"
                       background={@Mods/StardewUI/Sprites/ControlBorder}>
                    <lane orientation="vertical" layout="100% content">
                        <label font="dialogue" color="#6b3f19" layout="100% content" text={SelectionHeader} />
                        <label color="#4a2c10" scale="0.78" layout="100% content" text={SelectionText} />
                        <label font="dialogue" color="#6b3f19" margin="0, 2, 0, 0" layout="100% content" text={CompatibilityHeader} />
                        <label color="#4a2c10" scale="0.78" layout="100% content" text={CompatibilityText} />
                    </lane>
                </frame>
                <frame layout="stretch stretch"
                       margin="0, 6, 0, 0"
                       padding="6, 6, 56, 12"
                       background={@Mods/StardewUI/Sprites/ControlBorder}>
                    <scrollable layout="stretch stretch" peeking="128" scrollbar-margin="4, 0, 0, 0">
                        <lane orientation="vertical" layout="stretch content">
                            <lane *repeat={Entries}
                                  orientation="vertical"
                                  layout="100% content"
                                  margin="0, 0, 0, 4">
                                <frame layout="100% content"
                                       padding="6"
                                       background={@Mods/StardewUI/Sprites/ControlBorder}
                                       opacity={Opacity}>
                                    <lane orientation="vertical" layout="100% content">
                                        <label color="#4a2c10" layout="100% content" text={DisplayLine} />
                                        <label color="#7a4a21" scale="0.72" layout="100% content" text={DetailLabel} />
                                        <label *if={HasStatusLabel}
                                               color="#8a3b1a"
                                               scale="0.72"
                                               layout="100% content"
                                               text={StatusLabel} />
                                        <lane orientation="horizontal" vertical-content-alignment="middle" layout="100% content" margin="0, 2, 0, 0">
                                            <button *if={CanSelectFirst}
                                                    layout="content content"
                                                    padding="6, 2"
                                                    text={FirstActionLabel}
                                                    click=|^SelectFirst(this)| />
                                            <button *if={CanSelectSecond}
                                                    layout="content content"
                                                    margin="4, 0, 0, 0"
                                                    padding="6, 2"
                                                    text={SecondActionLabel}
                                                    click=|^SelectSecond(this)| />
                                            <label color="#6b3f19" scale="0.75" margin="6, 0, 0, 0" text={Marker} />
                                        </lane>
                                    </lane>
                                </frame>
                            </lane>
                            <label *if={IsInventoryEmpty}
                                   color="#5a3a1a"
                                   layout="100% content"
                                   text={InventoryEmptyMessage} />
                        </lane>
                    </scrollable>
                </frame>
            </lane>
            <frame layout="stretch stretch"
                   padding="10, 10, 56, 12"
                   background={@Mods/StardewUI/Sprites/ControlBorder}>
                <scrollable layout="stretch stretch" peeking="128" scrollbar-margin="4, 0, 0, 0">
                    <lane orientation="vertical" layout="stretch content">
                        <lane *if={ShowNurseryControls} orientation="vertical" layout="100% content">
                            <lane orientation="horizontal" vertical-content-alignment="middle" layout="100% content" margin="0, 0, 0, 4">
                                <image sprite={@Mods/StardewGenetics.Base/Sprites/breeding:seed} layout="26px 26px" margin="0, 0, 6, 0" />
                                <label font="dialogue" color="#4a2c10" layout="stretch content" text={NurseryQuantityLabel} />
                            </lane>
                            <lane orientation="horizontal" vertical-content-alignment="middle" layout="100% content" margin="0, 0, 0, 4">
                                <button layout="content content" padding="8, 2" text="-" click=|^DecreaseQuantity()| />
                                <textinput text={<>NurseryQuantityText}
                                           background={@Mods/StardewUI/Sprites/ControlBorder}
                                           layout="70px 36px"
                                           focusable="true" />
                                <button layout="content content" margin="4, 0, 0, 0" padding="8, 2" text="+" click=|^IncreaseQuantity()| />
                                <button layout="content content" margin="4, 0, 0, 0" padding="8, 2" text={MaxAttemptsPreview}
                                        click=|^MaxQuantity()| />
                            </lane>
                            <label color="#4a2c10" layout="100% content" text={NurseryFeeLabel} />
                            <label color="#6b3f19" scale="0.8" layout="100% content" text={NurseryCostPreview} />
                            <label color="#6b3f19" scale="0.8" layout="100% content" text={BatchDurationPreview} />
                            <button layout="content content" margin="0, 2, 0, 0" padding="6, 2"
                                    text={PolicyDetailsToggleLabel} click=|^TogglePolicyDetails()| />
                            <label *if={ShowPolicyDetails} color="#7a4a21" scale="0.75" layout="100% content" text={PolicyDetails} />
                            <label color="#6b3f19" scale="0.8" layout="100% content" text={ReductionPreview} />
                            <button layout="content content"
                                    margin="0, 6, 0, 0"
                                    padding="10, 4"
                                    text={StartOperationLabel}
                                    click=|^StartNursery()| />
                        </lane>
                        <lane *if={ShowBatchControls} orientation="vertical" layout="100% content">
                            <lane orientation="horizontal" vertical-content-alignment="middle" layout="100% content" margin="0, 0, 0, 4">
                                <image sprite={@Mods/StardewGenetics.Base/Sprites/breeding:parent} layout="26px 26px" margin="0, 0, 6, 0" />
                                <label font="dialogue" color="#4a2c10" layout="stretch content" text={BatchQuantityLabel} />
                            </lane>
                            <lane orientation="horizontal" vertical-content-alignment="middle" layout="100% content" margin="0, 0, 0, 4">
                                <button layout="content content" padding="8, 2" text="-" click=|^DecreaseQuantity()| />
                                <textinput text={<>BatchQuantityText}
                                           background={@Mods/StardewUI/Sprites/ControlBorder}
                                           layout="70px 36px"
                                           focusable="true" />
                                <button layout="content content" margin="4, 0, 0, 0" padding="8, 2" text="+" click=|^IncreaseQuantity()| />
                                <button layout="content content" margin="4, 0, 0, 0" padding="8, 2" text={MaxAttemptsPreview}
                                        click=|^MaxQuantity()| />
                            </lane>
                            <label color="#4a2c10" layout="100% content" text={BatchDurationLabel} />
                            <label color="#6b3f19" scale="0.8" layout="100% content" text={BatchDurationPreview} />
                            <label color="#6b3f19" scale="0.8" layout="100% content" text={BatchCostPreview} />
                            <button layout="content content" margin="0, 2, 0, 0" padding="6, 2"
                                    text={PolicyDetailsToggleLabel} click=|^TogglePolicyDetails()| />
                            <label *if={ShowPolicyDetails} color="#7a4a21" scale="0.75" layout="100% content" text={PolicyDetails} />
                            <label color="#6b3f19" scale="0.8" layout="100% content" text={ReductionPreview} />
                            <label color="#6b3f19" scale="0.8" layout="100% content" text={CompatibilityText} />
                            <button layout="content content"
                                    margin="0, 6, 0, 0"
                                    padding="10, 4"
                                    text={StartOperationLabel}
                                    click=|^StartBatch()| />
                        </lane>
                        <lane *if={ShowPredictionControls} orientation="vertical" layout="100% content">
                            <lane orientation="horizontal" vertical-content-alignment="middle" layout="100% content" margin="0, 0, 0, 4">
                                <image sprite={@Mods/StardewGenetics.Base/Sprites/breeding:chart} layout="26px 26px" margin="0, 0, 6, 0" />
                                <label font="dialogue" color="#4a2c10" layout="stretch content" text={PredictionHeader} />
                            </lane>
                            <lane orientation="horizontal" layout="100% content" margin="0, 0, 0, 4">
                                <button *repeat={PredictionModes}
                                        layout="content content"
                                        margin="0, 0, 4, 0"
                                        padding="8, 3"
                                        text={DisplayName}
                                        opacity={Opacity}
                                        click=|^SelectPredictionMode(this)| />
                            </lane>
                            <lane orientation="horizontal" layout="100% content" margin="0, 0, 0, 4">
                                <button layout="content content" padding="8, 3" text={StartOperationLabel}
                                        click=|^RunPrediction()| />
                                <button *if={ShowHighPrecisionAction}
                                        layout="content content"
                                        margin="4, 0, 0, 0"
                                        padding="8, 3"
                                        text={SecondaryOperationLabel}
                                        click=|^RunHighPrecisionPrediction()| />
                                <button layout="content content" margin="4, 0, 0, 0" padding="8, 3"
                                        text={CancelPredictionLabel} click=|^CancelPrediction()| />
                            </lane>
                            <lane *if={ShowTargetSelection} orientation="vertical" layout="100% content" margin="0, 0, 0, 4">
                                <label font="dialogue" color="#6b3f19" layout="100% content" text={TargetTraitsHeader} />
                                <lane orientation="horizontal" layout="100% content" margin="0, 2, 0, 0">
                                    <button *repeat={TargetTraits}
                                            layout="content content"
                                            margin="0, 0, 4, 4"
                                            padding="6, 2"
                                            text={DisplayName}
                                            opacity={Opacity}
                                            click=|^ToggleTargetTrait(this)| />
                                </lane>
                            </lane>
                            <label color="#4a2c10" layout="100% content" text={PredictionStrategyLabel} />
                            <label color="#6b3f19" scale="0.8" layout="100% content" text={PredictionReasonLabel} />
                            <label color="#6b3f19" scale="0.78" layout="100% content" text={PredictionCompatibilityLabel} />
                            <label color="#6b3f19" scale="0.78" layout="100% content" text={PredictionSampleLabel} />
                            <label *if={IsPredictionRunning} color="#7a4a21" scale="0.76" layout="100% content" text={PredictionProgressLabel} />
                            <label color="#7a4a21" scale="0.75" layout="100% content" text={PredictionUncertaintyLabel} />
                            <label color="#7a4a21" scale="0.75" layout="100% content" text={PredictionDenominatorLabel} />
                            <label color="#4a2c10" scale="0.8" layout="100% content" text={PredictionViableRateLabel} />
                            <label color="#4a2c10" scale="0.8" layout="100% content" text={PredictionFertilityRateLabel} />
                            <label color="#4a2c10" scale="0.8" layout="100% content" text={PredictionTargetLabel} />
                            <label color="#5a3a1a" scale="0.72" layout="100% content" text={PredictionParentSummary} />
                            <label *if={HasNoPrediction} color="#5a3a1a" layout="100% content" text={NoPredictionText} />
                            <lane *if={HasPrediction} orientation="vertical" layout="100% content">
                                <label *if={HasPredictionOutcomes} font="dialogue" color="#6b3f19" margin="0, 4, 0, 2" text={PredictionOutcomeHeader} />
                                <label *repeat={PredictionOutcomeRows} color="#4a2c10" scale="0.78" layout="100% content" text={DisplayLine} />
                                <label *if={HasPredictionGenotypes} font="dialogue" color="#6b3f19" margin="0, 4, 0, 2" text={PredictionGenotypeHeader} />
                                <label *repeat={PredictionGenotypeRows} color="#4a2c10" scale="0.78" layout="100% content" text={DisplayLine} />
                                <label *if={HasPredictionPhenotypes} font="dialogue" color="#6b3f19" margin="0, 4, 0, 2" text={PredictionPhenotypeHeader} />
                                <label *repeat={PredictionPhenotypeRows} color="#4a2c10" scale="0.78" layout="100% content" text={DisplayLine} />
                                <label *if={HasPredictionResistance} font="dialogue" color="#6b3f19" margin="0, 4, 0, 2" text={PredictionResistanceHeader} />
                                <label *repeat={PredictionResistanceRows} color="#4a2c10" scale="0.78" layout="100% content" text={DisplayLine} />
                                <label *if={HasPredictionPloidies} font="dialogue" color="#6b3f19" margin="0, 4, 0, 2" text={PredictionPloidyHeader} />
                                <label *repeat={PredictionPloidyRows} color="#4a2c10" scale="0.78" layout="100% content" text={DisplayLine} />
                                <label *if={HasPredictionChromosomes} font="dialogue" color="#6b3f19" margin="0, 4, 0, 2" text={PredictionChromosomeHeader} />
                                <label *repeat={PredictionChromosomeRows} color="#4a2c10" scale="0.78" layout="100% content" text={DisplayLine} />
                                <label *if={HasPredictionLinkages} font="dialogue" color="#6b3f19" margin="0, 4, 0, 2" text={PredictionLinkageHeader} />
                                <label *repeat={PredictionLinkageRows} color="#4a2c10" scale="0.78" layout="100% content" text={DisplayLine} />
                                <label *if={HasPredictionTargets} font="dialogue" color="#6b3f19" margin="0, 4, 0, 2" text={PredictionTargetHeader} />
                                <label *repeat={PredictionTargetRows} color="#4a2c10" scale="0.78" layout="100% content" text={DisplayLine} />
                                <label *if={HasPredictionUses} font="dialogue" color="#6b3f19" margin="0, 4, 0, 2" text={PredictionUsesHeader} />
                                <label *if={ShowPredictionUsesNotice} color="#7a4a21" scale="0.74" layout="100% content" text={PredictionUsesNotice} />
                                <lane *repeat={PredictionUseRows} orientation="vertical" layout="100% content" margin="0, 0, 0, 2">
                                    <label color="#4a2c10" scale="0.78" layout="100% content" text={DisplayLine} />
                                    <label *if={HasDetailLine} color="#7a4a21" scale="0.72" layout="100% content" text={DetailLine} />
                                </lane>
                            </lane>
                        </lane>
                        <lane orientation="horizontal" vertical-content-alignment="middle" layout="100% content" margin="0, 8, 0, 4">
                            <image sprite={@Mods/StardewGenetics.Base/Sprites/breeding:batch} layout="26px 26px" margin="0, 0, 6, 0" />
                            <label font="dialogue" color="#4a2c10" layout="stretch content" text={BatchesHeader} />
                            <button layout="content content"
                                    margin="6, 0, 0, 0"
                                    padding="8, 3"
                                    text={ClaimAllLabel}
                                    opacity={ClaimAllOpacity}
                                    click=|^ClaimAllBatches()| />
                        </lane>
                        <label *if={IsBatchesEmpty} color="#5a3a1a" layout="100% content" text={BatchesEmptyMessage} />
                        <lane *repeat={Batches}
                              orientation="vertical"
                              layout="100% content"
                              margin="0, 0, 0, 4">
                            <frame layout="100% content"
                                   padding="6"
                                   background={@Mods/StardewUI/Sprites/ControlBorder}
                                   opacity={Opacity}>
                                <lane orientation="vertical" layout="100% content">
                                    <label color="#4a2c10" layout="100% content" text={DisplayLine} />
                                    <label color="#6b3f19" scale="0.75" layout="100% content" text={ProgressLabel} />
                                    <label *if={HasAttemptBreakdown} color="#5a3a1a" scale="0.72" layout="100% content" text={AttemptBreakdown} />
                                    <button layout="content content"
                                            margin="0, 3, 0, 0"
                                            padding="6, 2"
                                            text={ClaimLabel}
                                            click=|^ClaimBatch(this)| />
                                </lane>
                            </frame>
                        </lane>
                    </lane>
                </scrollable>
            </frame>
        </lane>
    </lane>
</frame>

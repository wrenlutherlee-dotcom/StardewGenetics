<frame layout="80%[560..920] 86%[360..720]"
       padding="16"
       background={@Mods/StardewUI/Sprites/ControlBorder}>
    <lane orientation="vertical" layout="stretch stretch" horizontal-content-alignment="middle">
        <banner background={@Mods/StardewUI/Sprites/BannerBackground}
                background-border-thickness="48, 0"
                padding="12"
                text={Title} />
        <lane orientation="horizontal" vertical-content-alignment="middle" layout="100% content" margin="0, 8, 0, 0">
            <image sprite={@Mods/StardewGenetics.Base/Sprites/codex:sprout} layout="40px 40px" margin="0, 0, 10, 0" />
            <lane orientation="vertical" layout="stretch content">
                <label font="dialogue" color="#4a2c10" layout="100% content" text={ItemName} />
                <label color="#6b3f19" layout="100% content" text={StatusLabel} />
            </lane>
        </lane>
        <label margin="0, 6, 0, 6"
               color="#7a4a21"
               scale="0.85"
               layout="100% content"
               text={Note} />
        <frame *if={HasSections}
               layout="stretch stretch"
               padding="8, 8, 56, 12"
               background={@Mods/StardewUI/Sprites/ControlBorder}>
            <scrollable layout="stretch stretch" peeking="128" scrollbar-margin="4, 0, 0, 0">
                <lane orientation="vertical" layout="stretch content">
                    <lane *repeat={Sections}
                          orientation="vertical"
                          layout="100% content"
                          margin="0, 0, 0, 10">
                        <label font="dialogue"
                               color="#6b3f19"
                               layout="100% content"
                               text={Header} />
                        <lane *repeat={Rows}
                              orientation="vertical"
                              layout="100% content"
                              margin="12, 0, 0, 4">
                            <label color="#7a4a21"
                                   layout="100% content"
                                   text={Label} />
                            <label margin="8, 0, 0, 0"
                                   color="#4a2c10"
                                   layout="100% content"
                                   text={Value} />
                        </lane>
                    </lane>
                    <frame *if={HasVarietyPanel}
                           layout="100% content"
                           margin="0, 0, 0, 8"
                           padding="8"
                           background={@Mods/StardewUI/Sprites/ControlBorder}>
                        <lane orientation="vertical" layout="100% content">
                            <label font="dialogue"
                                   color="#6b3f19"
                                   layout="100% content"
                                   text={VarietyPanelHeader} />
                            <label *if={HasVarietyStatus}
                                   color="#7a4a21"
                                   scale="0.8"
                                   layout="100% content"
                                   text={VarietyStatusText} />
                            <label color="#7a4a21"
                                   scale="0.78"
                                   layout="100% content"
                                   text={VarietyFieldLabel} />
                            <lane orientation="horizontal" vertical-content-alignment="middle" layout="100% content" margin="0, 2, 0, 0">
                                <textinput text={<>VarietyNameInput}
                                           background={@Mods/StardewUI/Sprites/ControlBorder}
                                           layout="stretch 38px"
                                           focusable="true" />
                                <button layout="content content"
                                        margin="4, 0, 0, 0"
                                        padding="8, 3"
                                        text={VarietyRegisterLabel}
                                        click=|^RegisterVariety()| />
                            </lane>
                            <label *if={HasVarietyFeedback}
                                   color="#4a2c10"
                                   scale="0.78"
                                   layout="100% content"
                                   margin="0, 3, 0, 0"
                                   text={VarietyFeedback} />
                        </lane>
                    </frame>
                </lane>
            </scrollable>
        </frame>
        <frame *!if={HasSections}
               layout="stretch stretch"
               padding="12"
               background={@Mods/StardewUI/Sprites/ControlBorder}>
            <label color="#5a3a1a"
                   layout="100% content"
                   text={StatusLabel} />
        </frame>
        <label margin="0, 8, 0, 0"
               color="#5a3a1a"
               scale="0.75"
               layout="100% content"
               text={HelpText} />
    </lane>
</frame>

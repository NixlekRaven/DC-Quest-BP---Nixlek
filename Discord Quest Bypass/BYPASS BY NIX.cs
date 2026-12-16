using static System.Runtime.InteropServices.JavaScript.JSType;
using System.IO;
using System.Security.Cryptography;
using System.Threading.Channels;
using System;


`````````````````````````````````````````````````````````````````````````````````
`````````````````````COPY FROM BELLOW - delete window.$;`````````````````````````
`````````````````````````````````````````````````````````````````````````````````

(async function () {
    delete window.$;
    const wpRequire = webpackChunkdiscord_app.push([[Symbol()], {}, r => r]);
    webpackChunkdiscord_app.pop();

    const ApplicationStreamingStore = Object.values(wpRequire.c).find(x => x?.exports?.A?.__proto__?.getStreamerActiveStreamMetadata)?.exports?.A;
    const RunningGameStore = Object.values(wpRequire.c).find(x => x?.exports?.Ay?.getRunningGames)?.exports?.Ay;
    const QuestsStore = Object.values(wpRequire.c).find(x => x?.exports?.A?.__proto__?.getQuest)?.exports?.A;
    const ChannelStore = Object.values(wpRequire.c).find(x => x?.exports?.A?.__proto__?.getAllThreadsForParent)?.exports?.A;
    const GuildChannelStore = Object.values(wpRequire.c).find(x => x?.exports?.Ay?.getSFWDefaultChannel)?.exports?.Ay;
    const FluxDispatcher = Object.values(wpRequire.c).find(x => x?.exports?.h?.__proto__?.flushWaitQueue)?.exports?.h;
    const api = Object.values(wpRequire.c).find(x => x?.exports?.Bo?.get)?.exports?.Bo;

    if (!QuestsStore || !api) {
        console.log("%c[QuestEngine] Critical: Unable to hook Discord internals.", "color:red;font-weight:bold;");
        return;
    }

    const supportedTasks = ["WATCH_VIDEO", "PLAY_ON_DESKTOP", "STREAM_ON_DESKTOP", "PLAY_ACTIVITY", "WATCH_VIDEO_ON_MOBILE"];
    const isApp = typeof DiscordNative !== "undefined";

    const quests = [...QuestsStore.quests.values()].filter(q => {
        const status = q.userStatus;
        const config = q.config;
        const taskConfig = config.taskConfig ?? config.taskConfigV2;
        return status?.enrolledAt
            && !status?.completedAt
            && new Date(config.expiresAt).getTime() > Date.now()
            && supportedTasks.find(t => Object.keys(taskConfig?.tasks ?? {}).includes(t));
    });

    if (quests.length === 0) {
        console.log("%c[QuestEngine] No uncompleted quests found.", "color:#5865F2;font-weight:bold;");
        return;
    }

    console.log(`%c[QuestEngine] Found ${quests.length} quest(s). Starting...`, "color:#5865F2;font-weight:bold;");

    function doJob() {
        const quest = quests.pop();
        if (!quest) return;

        const pid = Math.floor(Math.random() * 30000) + 1000;
        const questName = quest.config.messages?.questName ?? quest.config.name ?? quest.id;
        const taskConfig = quest.config.taskConfig ?? quest.config.taskConfigV2;
        const taskName = supportedTasks.find(t => taskConfig.tasks[t] != null);
        const taskData = taskConfig.tasks[taskName];
        const applicationId = quest.config.application?.id ?? taskData?.applications?.[0]?.id;
        const secondsNeeded = taskData.target;
        let secondsDone = quest.userStatus?.progress?.[taskName]?.value ?? 0;

        console.log(`%c[QuestEngine] Quest: "${questName}" | Task: ${taskName} | AppID: ${applicationId}`, "color:#5865F2;font-weight:bold;");

        if (taskName === "WATCH_VIDEO" || taskName === "WATCH_VIDEO_ON_MOBILE") {
            const speed = 7;
            let completed = false;

            (async () => {
                while (true) {
                    const remaining = Math.min(speed, secondsNeeded - secondsDone);
                    await new Promise(r => setTimeout(r, remaining * 1000));

                    const timestamp = secondsDone + speed;
                    const res = await api.post({
                        url: `/quests/${quest.id}/video-progress`,
                        body: { timestamp: Math.min(secondsNeeded, timestamp + Math.random()) }
                    });
                    completed = res.body.completed_at != null;
                    secondsDone = Math.min(secondsNeeded, timestamp);
                    console.log(`[QuestEngine] Video progress: ${Math.floor(secondsDone)}/${secondsNeeded}`);

                    if (timestamp >= secondsNeeded) break;
                }
                if (!completed) {
                    await api.post({ url: `/quests/${quest.id}/video-progress`, body: { timestamp: secondsNeeded } });
                }
                console.log("%c[QuestEngine] Quest completed!", "color:lime;font-weight:bold;");
                doJob();
            })();

            console.log(`[QuestEngine] Spoofing video for "${questName}".`);

        } else if (taskName === "PLAY_ON_DESKTOP") {
            if (!isApp) {
                console.log("[QuestEngine] PLAY_ON_DESKTOP requires the Discord desktop app.");
                return;
            }

            api.get({ url: `/applications/public?application_ids=${applicationId}` }).then(res => {
                const appData = res.body[0];
                const exeName = appData.executables?.find(x => x.os === "win32")?.name?.replace(">", "")
                    ?? appData.name.replace(/[\/\\:*?"<>|]/g, "");

                const fakeGame = {
                    cmdLine: `C:\\Program Files\\${appData.name}\\${exeName}`,
                    exeName: exeName,
                    exePath: `c:/program files/${appData.name.toLowerCase()}/${exeName}`,
                    hidden: false,
                    isLauncher: false,
                    id: applicationId,
                    name: appData.name,
                    pid: pid,
                    pidPath: [pid],
                    processName: appData.name,
                    start: Date.now(),
                };

                const realGames = RunningGameStore.getRunningGames();
                const realGetRunningGames = RunningGameStore.getRunningGames;
                const realGetGameForPID = RunningGameStore.getGameForPID;

                RunningGameStore.getRunningGames = () => [fakeGame];
                RunningGameStore.getGameForPID = (p) => [fakeGame].find(x => x.pid === p);
                FluxDispatcher.dispatch({ type: "RUNNING_GAMES_CHANGE", removed: realGames, added: [fakeGame], games: [fakeGame] });

                const fn = data => {
                    const progress = quest.config.configVersion === 1
                        ? data.userStatus.streamProgressSeconds
                        : Math.floor(data.userStatus.progress.PLAY_ON_DESKTOP.value);
                    console.log(`[QuestEngine] Progress: ${progress}/${secondsNeeded}`);

                    if (progress >= secondsNeeded) {
                        console.log("%c[QuestEngine] Quest completed!", "color:lime;font-weight:bold;");
                        RunningGameStore.getRunningGames = realGetRunningGames;
                        RunningGameStore.getGameForPID = realGetGameForPID;
                        FluxDispatcher.dispatch({ type: "RUNNING_GAMES_CHANGE", removed: [fakeGame], added: [], games: [] });
                        FluxDispatcher.unsubscribe("QUESTS_SEND_HEARTBEAT_SUCCESS", fn);
                        doJob();
                    }
                };
                FluxDispatcher.subscribe("QUESTS_SEND_HEARTBEAT_SUCCESS", fn);

                console.log(`[QuestEngine] Spoofed game to "${appData.name}". Wait ~${Math.ceil((secondsNeeded - secondsDone) / 60)} min.`);
            });

        } else if (taskName === "STREAM_ON_DESKTOP") {
            if (!isApp) {
                console.log("[QuestEngine] STREAM_ON_DESKTOP requires the Discord desktop app.");
                return;
            }

            const realFunc = ApplicationStreamingStore.getStreamerActiveStreamMetadata;
            ApplicationStreamingStore.getStreamerActiveStreamMetadata = () => ({
                id: applicationId,
                pid,
                sourceName: null
            });

            const fn = data => {
                const progress = quest.config.configVersion === 1
                    ? data.userStatus.streamProgressSeconds
                    : Math.floor(data.userStatus.progress.STREAM_ON_DESKTOP.value);
                console.log(`[QuestEngine] Progress: ${progress}/${secondsNeeded}`);

                if (progress >= secondsNeeded) {
                    console.log("%c[QuestEngine] Quest completed!", "color:lime;font-weight:bold;");
                    ApplicationStreamingStore.getStreamerActiveStreamMetadata = realFunc;
                    FluxDispatcher.unsubscribe("QUESTS_SEND_HEARTBEAT_SUCCESS", fn);
                    doJob();
                }
            };
            FluxDispatcher.subscribe("QUESTS_SEND_HEARTBEAT_SUCCESS", fn);

            console.log(`[QuestEngine] Spoofed stream. Stream any window in VC for ~${Math.ceil((secondsNeeded - secondsDone) / 60)} min.`);
            console.log("[QuestEngine] Need at least 1 other person in the VC!");

        } else if (taskName === "PLAY_ACTIVITY") {
            const channelId = ChannelStore.getSortedPrivateChannels()[0]?.id
                ?? Object.values(GuildChannelStore.getAllGuilds()).find(x => x?.VOCAL?.length > 0)?.VOCAL[0]?.channel?.id;

            if (!channelId) {
                console.log("[QuestEngine] PLAY_ACTIVITY: No voice channel found.");
                return;
            }

            const streamKey = `call:${channelId}:1`;

            (async () => {
                console.log(`[QuestEngine] Starting PLAY_ACTIVITY heartbeat loop for "${questName}"...`);
                while (true) {
                    const res = await api.post({ url: `/quests/${quest.id}/heartbeat`, body: { stream_key: streamKey, terminal: false } });
                    const progress = res.body.progress.PLAY_ACTIVITY.value;
                    console.log(`[QuestEngine] Progress: ${progress}/${secondsNeeded}`);

                    await new Promise(r => setTimeout(r, 20 * 1000));

                    if (progress >= secondsNeeded) {
                        await api.post({ url: `/quests/${quest.id}/heartbeat`, body: { stream_key: streamKey, terminal: true } });
                        break;
                    }
                }
                console.log("%c[QuestEngine] Quest completed!", "color:lime;font-weight:bold;");
                doJob();
            })();
        }
    }

    doJob();
})();

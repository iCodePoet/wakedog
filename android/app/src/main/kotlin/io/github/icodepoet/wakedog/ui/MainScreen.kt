package io.github.icodepoet.wakedog.ui

import android.Manifest
import android.content.ActivityNotFoundException
import android.content.Intent
import android.os.Build
import android.provider.Settings
import android.text.format.DateFormat
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.animation.animateColorAsState
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.Card
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.LocalContentColor
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Slider
import androidx.compose.material3.SnackbarHost
import androidx.compose.material3.SnackbarHostState
import androidx.compose.material3.Surface
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalUriHandler
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.selected
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import io.github.icodepoet.wakedog.AppLanguage
import io.github.icodepoet.wakedog.R
import io.github.icodepoet.wakedog.listen.Detection
import io.github.icodepoet.wakedog.listen.ListeningPhase
import io.github.icodepoet.wakedog.listen.ListeningService
import io.github.icodepoet.wakedog.listen.ListeningState
import io.github.icodepoet.wakedog.listen.WordScore
import io.github.icodepoet.wakedog.spec.License
import io.github.icodepoet.wakedog.spec.ModelManifest
import io.github.icodepoet.wakedog.spec.Quality
import io.github.icodepoet.wakedog.spec.WordSetting
import kotlinx.coroutines.delay
import java.util.Date

private const val HIGHLIGHT_MS = 3_000L

@Composable
fun MainScreen(viewModel: MainViewModel, onLanguage: (String?) -> Unit) {
    val context = LocalContext.current
    val listening by viewModel.listening.collectAsStateWithLifecycle()
    val detections by viewModel.detections.collectAsStateWithLifecycle()
    val words by viewModel.words.collectAsStateWithLifecycle()
    val settings by viewModel.settings.collectAsStateWithLifecycle()
    val commonReady by viewModel.commonReady.collectAsStateWithLifecycle()
    val task by viewModel.task.collectAsStateWithLifecycle()
    val shared by viewModel.shared.collectAsStateWithLifecycle()
    val loadingShared by viewModel.loadingShared.collectAsStateWithLifecycle()
    val message by viewModel.message.collectAsStateWithLifecycle()

    val snackbar = remember { SnackbarHostState() }
    LaunchedEffect(message) {
        message?.let {
            snackbar.showSnackbar(it, withDismissAction = true)
            viewModel.messageShown()
        }
    }

    val microphoneNeeded = stringResource(R.string.microphone_needed)
    val permissions = rememberLauncherForActivityResult(ActivityResultContracts.RequestMultiplePermissions()) {
        // Listening works without the notification permission, but not without the microphone.
        if (ListeningService.hasMicrophonePermission(context)) ListeningService.start(context)
        else viewModel.showMessage(microphoneNeeded)
    }
    val start = {
        permissions.launch(
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
                arrayOf(Manifest.permission.RECORD_AUDIO, Manifest.permission.POST_NOTIFICATIONS)
            } else {
                arrayOf(Manifest.permission.RECORD_AUDIO)
            },
        )
    }
    val picker = rememberLauncherForActivityResult(ActivityResultContracts.OpenDocument()) { uri ->
        uri?.let(viewModel::import)
    }
    val noFilePicker = stringResource(R.string.no_file_picker)
    val pickFile = {
        try {
            // .onnx has no registered type, so the picker has to show every file.
            picker.launch(arrayOf("*/*"))
        } catch (_: ActivityNotFoundException) {
            viewModel.showMessage(noFilePicker)
        }
    }

    var askLicenseFor by remember { mutableStateOf<ModelManifest?>(null) }
    askLicenseFor?.let { word ->
        LicenseDialog(
            word = word,
            license = word.license ?: viewModel.catalog.common.license,
            attribution = word.attribution ?: viewModel.catalog.common.attribution,
            source = word.source ?: viewModel.catalog.common.source,
            includesCommon = !commonReady,
            commonAttribution = viewModel.catalog.common.attribution,
            onAccept = { viewModel.download(word); askLicenseFor = null },
            onDismiss = { askLicenseFor = null },
        )
    }

    Scaffold(snackbarHost = { SnackbarHost(snackbar) }) { padding ->
        Box(Modifier.fillMaxWidth().padding(padding), contentAlignment = Alignment.TopCenter) {
            LazyColumn(
                Modifier.widthIn(max = 640.dp).fillMaxHeight().padding(horizontal = 16.dp),
                verticalArrangement = Arrangement.spacedBy(12.dp),
            ) {
                item {
                    Text(
                        stringResource(R.string.app_name),
                        Modifier.padding(top = 16.dp),
                        style = MaterialTheme.typography.headlineMedium,
                        fontWeight = FontWeight.Bold,
                    )
                }
                item {
                    val anyEnabled = words.any { settings.word(it.id)?.enabled == true }
                    ListeningPanel(
                        state = listening,
                        latest = detections.firstOrNull(),
                        canStart = commonReady && anyEnabled,
                        hasWords = commonReady && words.isNotEmpty(),
                        onStart = start,
                        onStop = { ListeningService.stop(context) },
                    )
                }

                item { SectionTitle(stringResource(R.string.words)) }
                items(words, key = { "word-${it.id}" }) { word ->
                    WordCard(
                        word = word,
                        setting = settings.word(word.id),
                        score = listening.scores[word.id],
                        onEnabled = { viewModel.setEnabled(word, it) },
                        onThreshold = { viewModel.setThreshold(word, it) },
                        onDelete = { viewModel.delete(word) },
                    )
                }

                val available = (viewModel.catalog.words + shared.orEmpty()).filter { word -> !commonReady || words.none { it.id == word.id } }
                items(available, key = { "available-${it.id}" }) { word ->
                    val running = task?.takeIf { it.wordId == word.id }
                    AvailableRow(word, running?.progress, running != null, task == null) { askLicenseFor = word }
                }
                item {
                    Column {
                        if (loadingShared) {
                            Hint(stringResource(R.string.shared_loading))
                        } else if (shared == null) {
                            OutlinedButton(onClick = viewModel::loadShared) { Text(stringResource(R.string.shared_show)) }
                        }
                        OutlinedButton(onClick = pickFile, enabled = commonReady && task == null) {
                            Text(stringResource(R.string.import_file))
                        }
                        if (!commonReady) Hint(stringResource(R.string.import_needs_download))
                        if (task != null && task?.wordId == null) Hint(stringResource(R.string.importing))
                    }
                }

                item { SectionTitle(stringResource(R.string.recent_detections)) }
                if (detections.isEmpty()) item { Hint(stringResource(R.string.no_detections)) }
                items(detections, key = { "detection-${it.number}" }) { DetectionRow(it) }

                item { BatteryHint() }
                item { LanguageRow(onLanguage) }
                item { Spacer(Modifier.height(24.dp)) }
            }
        }
    }
}

@Composable
private fun ListeningPanel(
    state: ListeningState,
    latest: Detection?,
    canStart: Boolean,
    hasWords: Boolean,
    onStart: () -> Unit,
    onStop: () -> Unit,
) {
    // The number of the last detection whose highlight is over, so that coming back to the
    // screen later does not show an old detection as if it had just happened.
    var shown by rememberSaveable { mutableStateOf(0L) }
    LaunchedEffect(latest?.number) {
        if (latest != null && latest.number != shown) {
            delay((HIGHLIGHT_MS - (System.currentTimeMillis() - latest.timeMillis)).coerceIn(0, HIGHLIGHT_MS))
            shown = latest.number
        }
    }
    val detected = latest?.takeIf { it.number != shown }
    val listening = state.phase == ListeningPhase.LISTENING

    val color by animateColorAsState(
        when {
            detected != null -> MaterialTheme.colorScheme.primary
            listening -> MaterialTheme.colorScheme.primaryContainer
            else -> MaterialTheme.colorScheme.surfaceContainerHighest
        },
        label = "panel",
    )
    Surface(
        Modifier.fillMaxWidth(),
        shape = RoundedCornerShape(24.dp),
        color = color,
        contentColor = when {
            detected != null -> MaterialTheme.colorScheme.onPrimary
            listening -> MaterialTheme.colorScheme.onPrimaryContainer
            else -> MaterialTheme.colorScheme.onSurface
        },
    ) {
        Column(
            Modifier.padding(20.dp),
            horizontalAlignment = Alignment.CenterHorizontally,
            verticalArrangement = Arrangement.spacedBy(8.dp),
        ) {
            Column(
                Modifier.height(96.dp).semantics { liveRegion = LiveRegionMode.Polite },
                horizontalAlignment = Alignment.CenterHorizontally,
                verticalArrangement = Arrangement.Center,
            ) {
                Text(
                    when {
                        detected != null -> stringResource(R.string.detected, detected.displayName)
                        listening -> stringResource(R.string.phase_listening)
                        state.phase == ListeningPhase.STARTING -> stringResource(R.string.phase_starting)
                        else -> stringResource(R.string.phase_stopped)
                    },
                    style = MaterialTheme.typography.headlineMedium,
                    fontWeight = FontWeight.Bold,
                    textAlign = TextAlign.Center,
                )
                if (detected != null) {
                    Text(stringResource(R.string.notification_score, detected.score))
                } else if (state.phase == ListeningPhase.STOPPED && !canStart) {
                    Text(
                        stringResource(if (hasWords) R.string.enable_a_word else R.string.download_first),
                        textAlign = TextAlign.Center,
                    )
                }
            }
            if (listening) {
                Meter(state.level, null, LocalContentColor.current, LocalContentColor.current.copy(alpha = 0.2f))
                Text(
                    stringResource(R.string.microphone_level, state.processingMs),
                    style = MaterialTheme.typography.bodySmall,
                )
                if (state.silenced) Text(stringResource(R.string.silenced), fontWeight = FontWeight.Bold)
            }
            state.error?.let { Text(stringResource(R.string.listening_error, it), color = MaterialTheme.colorScheme.error) }
            if (state.phase == ListeningPhase.STOPPED) {
                Button(onClick = onStart, enabled = canStart) { Text(stringResource(R.string.start)) }
            } else {
                OutlinedButton(onClick = onStop) {
                    Text(
                        stringResource(R.string.stop),
                        color = if (detected != null) MaterialTheme.colorScheme.onPrimary else MaterialTheme.colorScheme.onSurface,
                    )
                }
            }
        }
    }
}

@Composable
private fun WordCard(
    word: ModelManifest,
    setting: WordSetting?,
    score: WordScore?,
    onEnabled: (Boolean) -> Unit,
    onThreshold: (Float) -> Unit,
    onDelete: () -> Unit,
) {
    val threshold = setting?.threshold ?: word.recommendedThreshold
    Card(Modifier.fillMaxWidth()) {
        Column(Modifier.padding(16.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Column(Modifier.weight(1f)) {
                    Text(word.displayName, style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.Bold)
                    Hint(word.license?.let { licenseLabel(it) } ?: stringResource(R.string.imported))
                }
                Switch(checked = setting?.enabled == true, onCheckedChange = onEnabled)
            }
            Meter(score?.recentPeak ?: 0f, threshold)
            Text(
                if (score == null) stringResource(R.string.score_idle)
                else stringResource(R.string.score_now, score.now, score.recentPeak),
                style = MaterialTheme.typography.bodyMedium,
            )
            Text(stringResource(R.string.sensitivity, threshold), style = MaterialTheme.typography.labelLarge)
            // To the right is more sensitive, which means a lower score is enough.
            Slider(value = 1f - threshold, onValueChange = { onThreshold(1f - it) }, valueRange = 0.05f..0.95f)
            Row(verticalAlignment = Alignment.CenterVertically) {
                Hint(stringResource(R.string.sensitivity_hint), Modifier.weight(1f))
                TextButton(onClick = onDelete) { Text(stringResource(R.string.delete)) }
            }
        }
    }
}

/** A bar from 0 to 1 with an optional line at [mark]. */
@Composable
private fun Meter(
    value: Float,
    mark: Float?,
    fill: Color = MaterialTheme.colorScheme.primary,
    track: Color = MaterialTheme.colorScheme.surfaceVariant,
) {
    val shape = RoundedCornerShape(6.dp)
    Box(
        Modifier.fillMaxWidth().height(12.dp).clip(shape).background(track),
    ) {
        val reached = mark == null || value >= mark
        Box(
            Modifier.fillMaxHeight().fillMaxWidth(value.coerceIn(0f, 1f)).background(
                if (reached) fill else MaterialTheme.colorScheme.outline,
            ),
        )
        if (mark != null) {
            Row(Modifier.fillMaxWidth(mark.coerceIn(0.01f, 1f)), horizontalArrangement = Arrangement.End) {
                Box(Modifier.width(3.dp).fillMaxHeight().background(MaterialTheme.colorScheme.onSurface))
            }
        }
    }
}

@Composable
private fun AvailableRow(
    word: ModelManifest,
    progress: Float?,
    running: Boolean,
    enabled: Boolean,
    onDownload: () -> Unit,
) {
    Column(Modifier.fillMaxWidth()) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Column(Modifier.weight(1f)) {
                Text(word.displayName, style = MaterialTheme.typography.titleMedium)
                word.quality?.let { Hint(describe(word, it)) }
                word.license?.let { Hint(licenseLabel(it)) }
            }
            if (running) CircularProgressIndicator()
            else OutlinedButton(onClick = onDownload, enabled = enabled) { Text(stringResource(R.string.download)) }
        }
        if (running && progress != null) {
            LinearProgressIndicator(progress = { progress }, modifier = Modifier.fillMaxWidth().padding(top = 8.dp))
        }
        HorizontalDivider(Modifier.padding(top = 8.dp))
    }
}

@Composable
private fun licenseLabel(license: License): String =
    if (license.nonCommercial) stringResource(R.string.non_commercial, license.id) else license.id

/** Helps to decide whether to try a shared word. */
@Composable
private fun describe(word: ModelManifest, quality: Quality): String {
    val grade = stringResource(
        when (quality.grade) {
            "good" -> R.string.grade_good
            "fair" -> R.string.grade_fair
            "experimental" -> R.string.grade_experimental
            else -> R.string.grade_unmeasured
        },
    )
    val quiet = quality.quiet
    val noisy = quality.noisy
    val real = quality.realVoices
    return listOfNotNull(
        word.contributor?.let { stringResource(R.string.shared_by, it, grade) } ?: stringResource(R.string.shared_by_others, grade),
        if (quiet != null && noisy != null) stringResource(R.string.quality_heard, quiet * 100, noisy * 100) else null,
        stringResource(R.string.quality_alarms, quality.falseAlarms, quality.speechHours),
        if (real != null) stringResource(R.string.quality_real_voices, real.heard, real.said, real.people)
        else stringResource(R.string.quality_no_real_voices),
    ).joinToString("\n")
}

@Composable
private fun LicenseDialog(
    word: ModelManifest,
    license: License,
    attribution: String,
    source: String,
    includesCommon: Boolean,
    commonAttribution: String,
    onAccept: () -> Unit,
    onDismiss: () -> Unit,
) {
    val links = LocalUriHandler.current
    AlertDialog(
        onDismissRequest = onDismiss,
        title = { Text(stringResource(R.string.license_title, word.displayName)) },
        text = {
            Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                Text(license.name, fontWeight = FontWeight.Bold)
                if (license.nonCommercial) Text(stringResource(R.string.license_non_commercial))
                word.quality?.let { Text(describe(word, it)) }
                Text(stringResource(R.string.license_attribution, attribution))
                if (includesCommon) Text(stringResource(R.string.license_common, commonAttribution))
                Row {
                    license.url?.let { url ->
                        TextButton(onClick = { links.openUri(url) }) { Text(stringResource(R.string.license_text)) }
                    }
                    TextButton(onClick = { links.openUri(source) }) { Text(stringResource(R.string.license_source)) }
                }
            }
        },
        confirmButton = { Button(onClick = onAccept) { Text(stringResource(R.string.license_accept)) } },
        dismissButton = { TextButton(onClick = onDismiss) { Text(stringResource(R.string.cancel)) } },
    )
}

@Composable
private fun DetectionRow(detection: Detection) {
    val time = remember(detection.timeMillis) {
        DateFormat.format("HH:mm:ss", Date(detection.timeMillis)).toString()
    }
    Row(Modifier.fillMaxWidth().padding(vertical = 4.dp)) {
        Text(time, Modifier.width(96.dp))
        Text(detection.displayName, Modifier.weight(1f), fontWeight = FontWeight.Bold)
        Text(stringResource(R.string.score_short, detection.score))
    }
}

@Composable
private fun BatteryHint() {
    val context = LocalContext.current
    Column {
        SectionTitle(stringResource(R.string.screen_off_title))
        Hint(stringResource(R.string.screen_off_hint))
        TextButton(
            onClick = {
                try {
                    context.startActivity(Intent(Settings.ACTION_IGNORE_BATTERY_OPTIMIZATION_SETTINGS))
                } catch (_: ActivityNotFoundException) {
                    context.startActivity(Intent(Settings.ACTION_SETTINGS))
                }
            },
        ) { Text(stringResource(R.string.battery_settings)) }
    }
}

@Composable
private fun LanguageRow(onChoose: (String?) -> Unit) {
    val context = LocalContext.current
    // The screen starts again when the language changes, so these cannot get old.
    val choice = remember { AppLanguage.choice(context) }
    val languages = remember { listOf(null) + AppLanguage.all(context) }
    val device = stringResource(R.string.language_device)
    var open by remember { mutableStateOf(false) }
    Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
        Text(stringResource(R.string.language), Modifier.weight(1f), style = MaterialTheme.typography.titleLarge)
        Box {
            OutlinedButton(onClick = { open = true }) { Text(choice?.let(AppLanguage::name) ?: device) }
            DropdownMenu(open, onDismissRequest = { open = false }) {
                for (language in languages) {
                    DropdownMenuItem(
                        text = {
                            Text(
                                language?.let(AppLanguage::name) ?: device,
                                fontWeight = if (language == choice) FontWeight.Bold else null,
                            )
                        },
                        onClick = {
                            open = false
                            if (language != choice) onChoose(language)
                        },
                        modifier = Modifier.semantics { selected = language == choice },
                    )
                }
            }
        }
    }
}

@Composable
private fun SectionTitle(text: String) =
    Text(text, Modifier.padding(top = 12.dp), style = MaterialTheme.typography.titleLarge)

@Composable
private fun Hint(text: String, modifier: Modifier = Modifier) = Text(
    text, modifier,
    style = MaterialTheme.typography.bodySmall,
    color = MaterialTheme.colorScheme.onSurfaceVariant,
)

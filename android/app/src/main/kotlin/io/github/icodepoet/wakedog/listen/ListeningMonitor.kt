package io.github.icodepoet.wakedog.listen

import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update

enum class ListeningPhase { STOPPED, STARTING, LISTENING }

data class WordScore(
    val now: Float,
    /** Highest score of about the last second, because one word only peaks for a moment. */
    val recentPeak: Float,
)

data class Detection(
    val number: Long,
    val wordId: String,
    val displayName: String,
    val score: Float,
    val timeMillis: Long,
)

data class ListeningState(
    val phase: ListeningPhase = ListeningPhase.STOPPED,
    val scores: Map<String, WordScore> = emptyMap(),
    /** Microphone loudness from 0 to 1. */
    val level: Float = 0f,
    val silenced: Boolean = false,
    /** Time spent on the latest 80 ms of audio. */
    val processingMs: Float = 0f,
    val chunks: Long = 0,
    val error: String? = null,
)

/** What the service is hearing, for the screen to show. */
class ListeningMonitor {
    private val _state = MutableStateFlow(ListeningState())
    val state: StateFlow<ListeningState> = _state.asStateFlow()

    private val _detections = MutableStateFlow<List<Detection>>(emptyList())
    /** Newest first. */
    val detections: StateFlow<List<Detection>> = _detections.asStateFlow()

    internal fun set(state: ListeningState) {
        _state.value = state
    }

    internal fun update(change: (ListeningState) -> ListeningState) = _state.update(change)

    internal fun add(wordId: String, displayName: String, score: Float): Detection {
        val number = (_detections.value.firstOrNull()?.number ?: 0) + 1
        val detection = Detection(number, wordId, displayName, score, System.currentTimeMillis())
        _detections.update { (listOf(detection) + it).take(MAX_DETECTIONS) }
        return detection
    }

    private companion object {
        const val MAX_DETECTIONS = 50
    }
}

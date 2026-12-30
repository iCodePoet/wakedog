package io.github.icodepoet.wakedog.ui

import android.app.Application
import android.content.Context
import android.net.Uri
import android.util.Log
import androidx.lifecycle.AndroidViewModel
import androidx.lifecycle.viewModelScope
import io.github.icodepoet.wakedog.AppLanguage
import io.github.icodepoet.wakedog.R
import io.github.icodepoet.wakedog.engine.InvalidModelException
import io.github.icodepoet.wakedog.spec.ModelManifest
import io.github.icodepoet.wakedog.spec.WordSetting
import io.github.icodepoet.wakedog.wakeDog
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.launch

/** A download or an import that is running. [progress] is null when it is not known. */
data class ModelTask(val wordId: String?, val progress: Float?)

class MainViewModel(app: Application) : AndroidViewModel(app) {
    private val models = app.wakeDog.models
    private val settingsStore = app.wakeDog.settings
    private val monitor = app.wakeDog.monitor
    private val texts: Context get() = AppLanguage.wrap(getApplication())

    val catalog = models.catalog
    val commonReady = models.commonReady
    val words = models.words
    val settings = settingsStore.settings
    val listening = monitor.state
    val detections = monitor.detections

    private val _task = MutableStateFlow<ModelTask?>(null)
    val task: StateFlow<ModelTask?> = _task.asStateFlow()

    private val _shared = MutableStateFlow<List<ModelManifest>?>(null)
    /** The words that people shared, or null until the user asks for them. */
    val shared: StateFlow<List<ModelManifest>?> = _shared.asStateFlow()

    private val _loadingShared = MutableStateFlow(false)
    val loadingShared: StateFlow<Boolean> = _loadingShared.asStateFlow()

    private val _message = MutableStateFlow<String?>(null)
    val message: StateFlow<String?> = _message.asStateFlow()

    fun download(word: ModelManifest) = runTask(ModelTask(word.id, 0f), R.string.download_failed) {
        models.download(word) { _task.value = ModelTask(word.id, it) }
        settingsStore.update { it.with(WordSetting(word.id, threshold = word.recommendedThreshold)) }
    }

    fun loadShared() {
        if (_loadingShared.value) return
        _loadingShared.value = true
        viewModelScope.launch {
            try {
                val found = models.sharedWords()
                _shared.value = found
                if (found.all { new -> words.value.any { it.id == new.id } }) {
                    _message.value = texts.getString(R.string.shared_none)
                }
            } catch (e: CancellationException) {
                throw e
            } catch (e: Exception) {
                Log.w("MainViewModel", "No list of shared words", e)
                _message.value = texts.getString(R.string.shared_failed, e.message ?: e.javaClass.simpleName)
            } finally {
                _loadingShared.value = false
            }
        }
    }

    fun import(uri: Uri) = runTask(ModelTask(null, null), R.string.import_failed) {
        val word = models.import(uri)
        settingsStore.update { it.with(WordSetting(word.id, threshold = word.recommendedThreshold)) }
        _message.value = texts.getString(R.string.import_done, word.displayName)
    }

    fun delete(word: ModelManifest) {
        viewModelScope.launch {
            settingsStore.update { it.without(word.id) }
            models.delete(word.id)
        }
    }

    fun setEnabled(word: ModelManifest, enabled: Boolean) =
        settingsStore.update { it.with(setting(word).copy(enabled = enabled)) }

    fun setThreshold(word: ModelManifest, threshold: Float) =
        settingsStore.update { it.with(setting(word).copy(threshold = threshold)) }

    private fun setting(word: ModelManifest) = settings.value.word(word.id)
        ?: WordSetting(word.id, enabled = false, threshold = word.recommendedThreshold)

    fun showMessage(text: String) {
        _message.value = text
    }

    fun messageShown() {
        _message.value = null
    }

    private fun runTask(task: ModelTask, failure: Int, block: suspend () -> Unit) {
        if (_task.value != null) return
        _task.value = task
        viewModelScope.launch {
            try {
                block()
            } catch (e: CancellationException) {
                throw e
            } catch (e: Exception) {
                Log.w("MainViewModel", "Model task failed", e)
                val texts = texts
                val reason = if (e is InvalidModelException) texts.getString(R.string.not_a_word_model, e.message) else e.message
                _message.value = texts.getString(failure, reason ?: e.javaClass.simpleName)
            } finally {
                _task.value = null
            }
        }
    }
}
